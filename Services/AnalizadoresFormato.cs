using System.Globalization;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;

namespace SmartProcessAI.Services;

public class Detectado
{
    public ResultadoRegla Resultado { get; set; } = ResultadoRegla.Ok();
    public string Riesgo { get; set; } = "Medio";
}

public class ResultadoArchivo
{
    // nombre del formato reconocido; null si el archivo no tiene un formato de la empresa
    public string? Formato { get; set; }
    public List<Detectado> Detectados { get; set; } = new();
}

// lee los formatos actuales de la empresa y aplica las reglas R-04, R-05 y R-06
public class AnalizadoresFormato
{
    private readonly MotorReglasService _motor;

    public AnalizadoresFormato(MotorReglasService motor)
    {
        _motor = motor;
    }

    public ResultadoArchivo Analizar(string ruta, string nombre)
    {
        var extension = Path.GetExtension(nombre).ToLowerInvariant();
        try
        {
            if (extension == ".xlsx")
            {
                using var flujo = File.OpenRead(ruta);
                return AnalizarLibro(LectorXlsx.Leer(flujo));
            }
            if (extension == ".pdf")
                return AnalizarPdf(LeerLineasPdf(ruta));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or System.Xml.XmlException)
        {
            // archivo dañado o con otra estructura: se trata como no reconocido
        }
        return new ResultadoArchivo();
    }

    // ---------- Excel ----------

    private static string Celda(Dictionary<string, string> hoja, string referencia) =>
        hoja.TryGetValue(referencia, out var v) ? v : string.Empty;

    private static decimal? Numero(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return null;
        texto = texto.Replace("$", "").Replace(",", "").Trim();
        if (texto == "-")
            return 0m;
        return decimal.TryParse(texto, NumberStyles.Number | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    private static Dictionary<string, string>? Hoja(Dictionary<string, Dictionary<string, string>> libro, string nombre)
    {
        var clave = libro.Keys.FirstOrDefault(k => k.Trim().Equals(nombre, StringComparison.OrdinalIgnoreCase));
        return clave == null ? null : libro[clave];
    }

    private ResultadoArchivo AnalizarLibro(Dictionary<string, Dictionary<string, string>> libro)
    {
        var resultado = new ResultadoArchivo();

        // F-AUDIO-008: checklist de recepción de puesto
        foreach (var hoja in libro.Values)
        {
            if (Celda(hoja, "N3").Contains("F-AUDIO-008", StringComparison.OrdinalIgnoreCase))
            {
                resultado.Formato = "F-AUDIO-008 Recepción de puesto de gerente de sucursal";
                for (int fila = 17; fila <= 43; fila++)
                {
                    if (!int.TryParse(Celda(hoja, "C" + fila), out var numero))
                        continue;
                    bool si = new[] { "F", "G", "H" }.Any(c => Celda(hoja, c + fila) != "");
                    bool no = new[] { "J", "K", "L" }.Any(c => Celda(hoja, c + fila) != "");
                    if (si == no)
                        continue;
                    var r = _motor.ValidarChecklist(numero, Celda(hoja, "D" + fila), si ? "SI" : "NO");
                    if (!r.Cumple)
                        resultado.Detectados.Add(new Detectado { Resultado = r, Riesgo = numero <= 2 ? "Alto" : "Medio" });
                }
                return resultado;
            }
        }

        // Informe de visita (cédulas de arqueo e inventario)
        var informe = Hoja(libro, "Informe Auditoria");
        if (informe != null && Celda(informe, "B1").Contains("GRUPO CALMA", StringComparison.OrdinalIgnoreCase))
        {
            resultado.Formato = "Informe de visita (arqueos e inventario selectivo)";
            AgregarArqueos(resultado,
                Numero(Celda(informe, "E15")), Numero(Celda(informe, "E16")), Numero(Celda(informe, "E18")),
                Numero(Celda(informe, "E27")), Numero(Celda(informe, "E28")), Numero(Celda(informe, "E29")),
                Numero(Celda(informe, "E31")));

            var inventario = Hoja(libro, "Cedula_2");
            if (inventario != null)
            {
                for (int fila = 9; fila <= 144; fila++)
                {
                    var sap = Numero(Celda(inventario, "E" + fila));
                    var fisico = Numero(Celda(inventario, "F" + fila));
                    var codigo = Celda(inventario, "C" + fila);
                    if (sap == null || fisico == null || codigo == "")
                        continue;
                    var r = _motor.ValidarConteo(codigo, Celda(inventario, "D" + fila), sap.Value, fisico.Value);
                    if (!r.Cumple)
                        resultado.Detectados.Add(new Detectado { Resultado = r, Riesgo = "Medio" });
                }
            }
        }
        return resultado;
    }

    private void AgregarArqueos(ResultadoArchivo resultado, decimal? ingresos, decimal? fondo, decimal? comprobados,
        decimal? efectivo, decimal? pendiente, decimal? gastos, decimal? asignado)
    {
        if (ingresos != null && fondo != null && comprobados != null)
        {
            var r = _motor.ValidarArqueo("caja general y fondo para cambios", ingresos.Value + fondo.Value, comprobados.Value);
            if (!r.Cumple)
                resultado.Detectados.Add(new Detectado { Resultado = r, Riesgo = RiesgoPorMonto(comprobados.Value - ingresos.Value - fondo.Value) });
        }
        if (efectivo != null && gastos != null && asignado != null)
        {
            decimal total = efectivo.Value + (pendiente ?? 0m) + gastos.Value;
            var r = _motor.ValidarArqueo("caja chica", asignado.Value, total);
            if (!r.Cumple)
                resultado.Detectados.Add(new Detectado { Resultado = r, Riesgo = RiesgoPorMonto(total - asignado.Value) });
        }
    }

    private static string RiesgoPorMonto(decimal diferencia)
    {
        var monto = Math.Abs(diferencia);
        if (monto < 10m) return "Bajo";
        if (monto < 100m) return "Medio";
        if (monto < 500m) return "Alto";
        return "Critico";
    }

    // ---------- PDF ----------

    private static List<string> LeerLineasPdf(string ruta)
    {
        var lineas = new List<string>();
        using var pdf = PdfDocument.Open(ruta);
        foreach (var pagina in pdf.GetPages())
        {
            var filas = new List<(double Y, List<(double X, string T)> Palabras)>();
            foreach (var palabra in pagina.GetWords())
            {
                double y = palabra.BoundingBox.Bottom;
                var fila = filas.FirstOrDefault(f => Math.Abs(f.Y - y) < 3);
                if (fila.Palabras == null)
                {
                    fila = (y, new List<(double, string)>());
                    filas.Add(fila);
                }
                fila.Palabras.Add((palabra.BoundingBox.Left, palabra.Text));
            }
            foreach (var fila in filas.OrderByDescending(f => f.Y))
                lineas.Add(string.Join(" ", fila.Palabras.OrderBy(p => p.X).Select(p => p.T)));
        }
        return lineas;
    }

    private static readonly Regex DineroRx = new(@"\$\s*(-?[\d,]+(?:\.\d+)?)|\$\s*-", RegexOptions.Compiled);
    private static readonly Regex NumeroRx = new(@"^-?\d[\d,]*(?:\.\d+)?$", RegexOptions.Compiled);

    private static decimal? DineroDe(IEnumerable<string> lineas, string etiqueta)
    {
        foreach (var linea in lineas)
        {
            int pos = linea.IndexOf(etiqueta, StringComparison.OrdinalIgnoreCase);
            if (pos < 0)
                continue;
            var m = DineroRx.Match(linea, pos + etiqueta.Length);
            if (m.Success)
                return m.Groups[1].Success ? Numero(m.Groups[1].Value) : 0m;
        }
        return null;
    }

    private ResultadoArchivo AnalizarPdf(List<string> lineas)
    {
        var resultado = new ResultadoArchivo();
        var texto = string.Join("\n", lineas);

        if (texto.Contains("F-AUDIO-009", StringComparison.OrdinalIgnoreCase))
        {
            resultado.Formato = "F-AUDIO-009 Reporte de conteo";
            foreach (var linea in lineas)
            {
                var fila = TomarFila(linea, 3);
                if (fila == null)
                    continue;
                var r = _motor.ValidarConteo(fila.Value.Codigo, fila.Value.Descripcion, fila.Value.Numeros[1], fila.Value.Numeros[0]);
                if (!r.Cumple)
                    resultado.Detectados.Add(new Detectado { Resultado = r, Riesgo = "Medio" });
            }
        }
        else if (texto.Contains("F-AUDIO-010", StringComparison.OrdinalIgnoreCase))
        {
            resultado.Formato = "F-AUDIO-010 Contabilización de stocks";
            foreach (var linea in lineas)
            {
                var fila = TomarFila(linea, 5);
                if (fila == null)
                    continue;
                var n = fila.Value.Numeros; // existencia, contado, diferencia, precio, total
                var descripcion = System.Text.RegularExpressions.Regex.Replace(fila.Value.Descripcion, @"\s\d{1,3}$", "");
                var r = _motor.ValidarConteo(fila.Value.Codigo, descripcion, n[0], n[1]);
                if (!r.Cumple)
                {
                    var riesgo = RiesgoPorMonto(Math.Abs(n[1] - n[0]) * n[3]);
                    resultado.Detectados.Add(new Detectado { Resultado = r, Riesgo = riesgo == "Bajo" ? "Medio" : riesgo });
                }
            }
        }
        else if (texto.Contains("GRUPO CALMA", StringComparison.OrdinalIgnoreCase) &&
                 texto.Contains("Fondos comprobados", StringComparison.OrdinalIgnoreCase))
        {
            resultado.Formato = "Informe de visita (arqueos)";
            AgregarArqueos(resultado,
                DineroDe(lineas, "Ingresos por venta"), DineroDe(lineas, "Fondo de Cambio asignado"),
                DineroDe(lineas, "Total, Fondos comprobados"),
                DineroDe(lineas, "Efectivo encontrado"), DineroDe(lineas, "Pendiente de reintegro"),
                DineroDe(lineas, "Gastos comprobados"), DineroDe(lineas, "Fondo asignado"));
        }
        return resultado;
    }

    // una fila de tabla: código, descripción y al final N valores numéricos
    private static (string Codigo, string Descripcion, decimal[] Numeros)? TomarFila(string linea, int cantidad)
    {
        var partes = linea.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length < cantidad + 2)
            return null;
        var finales = partes[^cantidad..];
        if (!finales.All(p => NumeroRx.IsMatch(p)))
            return null;
        var resto = partes[..^cantidad];
        var codigo = resto[0];
        var descripcion = string.Join(" ", resto.Skip(1));
        if (!descripcion.Any(char.IsLetter) || !codigo.Any(char.IsLetterOrDigit))
            return null;
        return (codigo, descripcion, finales.Select(p => Numero(p)!.Value).ToArray());
    }
}
