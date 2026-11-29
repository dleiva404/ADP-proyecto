using System.IO.Compression;
using System.Xml.Linq;

namespace SmartProcessAI.Services;

// lector mínimo de .xlsx (celdas con texto o número), sin librerías externas
public static class LectorXlsx
{
    public static Dictionary<string, Dictionary<string, string>> Leer(Stream flujo)
    {
        var resultado = new Dictionary<string, Dictionary<string, string>>();
        using var zip = new ZipArchive(flujo, ZipArchiveMode.Read);

        var compartidas = new List<string>();
        var entradaCompartidas = zip.GetEntry("xl/sharedStrings.xml");
        if (entradaCompartidas != null)
        {
            var doc = Cargar(entradaCompartidas);
            foreach (var si in doc.Root!.Elements().Where(e => e.Name.LocalName == "si"))
                compartidas.Add(string.Concat(si.Descendants().Where(e => e.Name.LocalName == "t").Select(t => t.Value)));
        }

        var libro = Cargar(zip.GetEntry("xl/workbook.xml") ?? throw new InvalidDataException("Libro no válido."));
        var relaciones = Cargar(zip.GetEntry("xl/_rels/workbook.xml.rels") ?? throw new InvalidDataException("Libro no válido."))
            .Root!.Elements().ToDictionary(e => (string)e.Attribute("Id")!, e => (string)e.Attribute("Target")!);

        foreach (var hoja in libro.Descendants().Where(e => e.Name.LocalName == "sheet"))
        {
            var nombre = (string)hoja.Attribute("name")!;
            var idRel = hoja.Attributes().First(a => a.Name.LocalName == "id").Value;
            if (!relaciones.TryGetValue(idRel, out var destino))
                continue;
            destino = destino.TrimStart('/');
            var ruta = destino.StartsWith("xl/") ? destino : "xl/" + destino;
            var entrada = zip.GetEntry(ruta);
            if (entrada == null)
                continue;

            var celdas = new Dictionary<string, string>();
            foreach (var c in Cargar(entrada).Descendants().Where(e => e.Name.LocalName == "c"))
            {
                var referencia = (string?)c.Attribute("r");
                if (referencia == null)
                    continue;
                var tipo = (string?)c.Attribute("t");
                string? valor;
                if (tipo == "inlineStr")
                    valor = string.Concat(c.Descendants().Where(e => e.Name.LocalName == "t").Select(t => t.Value));
                else
                {
                    valor = c.Elements().FirstOrDefault(e => e.Name.LocalName == "v")?.Value;
                    if (tipo == "s" && valor != null && int.TryParse(valor, out var i) && i < compartidas.Count)
                        valor = compartidas[i];
                }
                if (!string.IsNullOrWhiteSpace(valor))
                    celdas[referencia] = valor.Trim();
            }
            resultado[nombre] = celdas;
        }
        return resultado;
    }

    private static XDocument Cargar(ZipArchiveEntry entrada)
    {
        using var s = entrada.Open();
        return XDocument.Load(s);
    }
}
