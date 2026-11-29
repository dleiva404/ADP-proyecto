namespace SmartProcessAI.Services;

// reglas programadas, estas no usan ML.NET
public class MotorReglasService
{
    private readonly decimal _umbralActivoFijo;

    // 1000 es un ejemplo, el umbral real lo define el auditor
    public MotorReglasService(decimal umbralActivoFijo = 1000m)
    {
        _umbralActivoFijo = umbralActivoFijo;
    }

    // R-01 y R-02: tipo de documento según el cliente
    public ResultadoRegla ValidarTipoDocumento(string tipoCliente, string tipoDocumento)
    {
        var cmp = StringComparison.OrdinalIgnoreCase;
        bool esContribuyente = tipoCliente.Equals("ContribuyenteIVA", cmp);
        bool esConsumidorFinal = tipoCliente.Equals("ConsumidorFinal", cmp);

        if (!esContribuyente && !esConsumidorFinal)
            return ResultadoRegla.Falla("Tipo de cliente no reconocido.", "R-00");

        if (esContribuyente && !tipoDocumento.Equals("CreditoFiscal", cmp))
            return ResultadoRegla.Falla(
                "A un contribuyente de IVA le corresponde un Comprobante de Crédito Fiscal.",
                "R-01");

        if (esConsumidorFinal && !tipoDocumento.Equals("Factura", cmp))
            return ResultadoRegla.Falla(
                "A un consumidor final le corresponde una Factura.",
                "R-02");

        return ResultadoRegla.Ok();
    }

    // R-03: compra de monto alto registrada como gasto
    public ResultadoRegla ValidarClasificacionCompra(Compra compra)
    {
        bool esGasto = compra.ClasificacionRegistrada
            .Equals("Gasto", StringComparison.OrdinalIgnoreCase);

        if (esGasto && compra.Monto >= _umbralActivoFijo)
            return ResultadoRegla.Falla(
                $"La compra '{compra.Descripcion}' (${compra.Monto:N2}) supera el umbral " +
                "de activo fijo y está registrada como gasto.",
                "R-03");

        return ResultadoRegla.Ok();
    }

    // R-04: diferencia en arqueo de fondos
    public ResultadoRegla ValidarArqueo(string detalle, decimal fondosAComprobar, decimal fondosComprobados)
    {
        decimal diferencia = fondosComprobados - fondosAComprobar;
        if (Math.Abs(diferencia) < 0.01m)
            return ResultadoRegla.Ok();

        string tipo = diferencia < 0 ? "faltante" : "sobrante";
        return ResultadoRegla.Falla(
            $"Arqueo de {detalle}: {tipo} de ${Math.Abs(diferencia):N2} " +
            $"(fondos a comprobar ${fondosAComprobar:N2}, fondos comprobados ${fondosComprobados:N2}).",
            "R-04");
    }

    // R-05: diferencia entre la existencia y el conteo físico
    public ResultadoRegla ValidarConteo(string codigo, string descripcion, decimal existencia, decimal contado)
    {
        decimal diferencia = contado - existencia;
        if (diferencia == 0)
            return ResultadoRegla.Ok();

        string tipo = diferencia < 0 ? "faltante" : "sobrante";
        string nombre = string.IsNullOrWhiteSpace(descripcion) ? codigo : $"{codigo} - {descripcion}";
        return ResultadoRegla.Falla(
            $"Artículo {nombre}: {tipo} de {Math.Abs(diferencia):0.##} unidades " +
            $"(existencia {existencia:0.##}, contado {contado:0.##}).",
            "R-05");
    }

    // R-06: respuesta de riesgo en el checklist de recepción de puesto (F-AUDIO-008)
    private static readonly Dictionary<int, string> RespuestasDeRiesgo = new()
    {
        [1] = "NO",
        [2] = "SI",
        [3] = "NO",
        [6] = "SI"
    };

    public ResultadoRegla ValidarChecklist(int numero, string pregunta, string respuesta)
    {
        if (!RespuestasDeRiesgo.TryGetValue(numero, out var riesgo) ||
            !respuesta.Equals(riesgo, StringComparison.OrdinalIgnoreCase))
            return ResultadoRegla.Ok();

        return ResultadoRegla.Falla(
            $"Checklist de recepción de puesto, pregunta {numero} (\"{pregunta.Trim()}\"): se respondió {respuesta.ToUpperInvariant()}.",
            "R-06");
    }
}
