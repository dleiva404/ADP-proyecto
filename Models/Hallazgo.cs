using System.ComponentModel.DataAnnotations.Schema;

namespace SmartProcessAI.Models;

public class Hallazgo
{
    // los hallazgos de una tarea toman el proceso de la tarea; los de un documento, el de la auditoría
    [NotMapped]
    public string? NombreProceso => Tarea?.Proceso?.Nombre ?? Auditoria?.Proceso?.Nombre;

    public int Id { get; set; }
    public string Descripcion { get; set; } = string.Empty;
    public string Riesgo { get; set; } = string.Empty;
    public DateTime Fecha { get; set; } = DateTime.Now;
    public string Estado { get; set; } = EstadosHallazgo.Pendiente;

    public int AuditoriaId { get; set; }
    public Auditoria? Auditoria { get; set; }

    public int? TareaId { get; set; }
    public Tarea? Tarea { get; set; }

    public int? ReglaId { get; set; }
    public Regla? Regla { get; set; }

    public int UsuarioId { get; set; }
    public Usuario? Usuario { get; set; }

    public int? AreaId { get; set; }
    public Area? Area { get; set; }

    public ICollection<Recomendacion> Recomendaciones { get; set; } = new List<Recomendacion>();
    public ICollection<Evidencia> Evidencias { get; set; } = new List<Evidencia>();
    public ICollection<Decision> Decisiones { get; set; } = new List<Decision>();
    public ICollection<Correccion> Correcciones { get; set; } = new List<Correccion>();
}
