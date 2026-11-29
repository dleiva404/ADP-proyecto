using SmartProcessAI.Models;

namespace SmartProcessAI.ViewModels;

// datos de la pantalla de Reportes (vista 11 del documento)
public class ReporteViewModel
{
    // filtros que elige el usuario
    public DateTime Desde { get; set; }
    public DateTime Hasta { get; set; }
    public bool IncluirResumen { get; set; } = true;
    public bool IncluirAprobadas { get; set; } = true;
    public bool IncluirRechazados { get; set; }
    public bool IncluirHistorial { get; set; } = true;
    public int? AreaId { get; set; }
    public string AreaNombre { get; set; } = "Todas las áreas";
    public List<Area> Areas { get; set; } = new();

    // vista previa
    public int Auditorias { get; set; }
    public int Hallazgos { get; set; }
    public int Aprobados { get; set; }
    public int Rechazados { get; set; }
    public int EnRevision { get; set; }
    public int MinutosAhorrados { get; set; }

    // gráfica: hallazgos por nivel de riesgo
    public int Bajo { get; set; }
    public int Medio { get; set; }
    public int Alto { get; set; }
    public int Critico { get; set; }

    // contenido del reporte
    public List<Hallazgo> ListaHallazgos { get; set; } = new();
    public List<Hallazgo> ListaAprobados { get; set; } = new();
    public List<Hallazgo> ListaRechazados { get; set; } = new();
    public List<Decision> ListaHistorial { get; set; } = new();

    // datos para el encabezado del reporte impreso
    public string GeneradoPor { get; set; } = string.Empty;
    public DateTime GeneradoEl { get; set; } = DateTime.Now;

    public int MaximoRiesgo => Math.Max(1, new[] { Bajo, Medio, Alto, Critico }.Max());

    // porcentaje del ancho de la barra en la gráfica
    public int Ancho(int valor) => (int)Math.Round(valor * 100.0 / MaximoRiesgo);
}
