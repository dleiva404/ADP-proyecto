namespace SmartProcessAI.Services;

public class ResumenReporte
{
    public int Total { get; set; }
    public Dictionary<string, int> PorEstado { get; set; } = new();
    public Dictionary<string, int> PorRiesgo { get; set; } = new();
    public int MinutosAhorradosMes { get; set; }
}
