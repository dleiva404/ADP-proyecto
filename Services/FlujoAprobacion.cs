using SmartProcessAI.Models;

namespace SmartProcessAI.Services;

public static class FlujoAprobacion
{
    public static string? Aplicar(Hallazgo h, string rol, string accion,
                                  string? comentario, int usuarioId)
    {
        if (h.Auditoria != null && h.Auditoria.Estado != EstadosAuditoria.Abierta)
            return "La auditoría no está abierta; no se puede decidir sobre sus hallazgos.";

        string? nuevo = null;

        if (rol == RolesSistema.Jefe && h.Estado == EstadosHallazgo.Pendiente)
        {
            if (accion == AccionesDecision.Aprobar)
                nuevo = EstadosHallazgo.EnRevisionGerente;
            else if (accion == AccionesDecision.Rechazar)
                nuevo = EstadosHallazgo.RechazadoPorJefe;
        }
        else if (rol == RolesSistema.Gerente)
        {
            if (h.Estado == EstadosHallazgo.EnRevisionGerente && accion == AccionesDecision.Aprobar)
                nuevo = EstadosHallazgo.Aprobado;
            else if (h.Estado == EstadosHallazgo.EnRevisionGerente && accion == AccionesDecision.Rechazar)
                nuevo = EstadosHallazgo.RechazadoPorGerente;
            else if ((h.Estado == EstadosHallazgo.RechazadoPorJefe ||
                      h.Estado == EstadosHallazgo.RechazadoPorGerente) &&
                     accion == AccionesDecision.Reactivar)
                nuevo = EstadosHallazgo.EnRevisionGerente;
        }

        if (nuevo == null)
            return "Esa acción no está permitida para este hallazgo en su estado actual.";

        if (accion != AccionesDecision.Aprobar && string.IsNullOrWhiteSpace(comentario))
            return "El comentario es obligatorio para rechazar o reactivar.";

        h.Estado = nuevo;
        h.Decisiones.Add(new Decision
        {
            HallazgoId = h.Id,
            UsuarioId = usuarioId,
            Nivel = rol == RolesSistema.Gerente ? NivelesDecision.Gerente : NivelesDecision.Jefe,
            Accion = accion,
            Comentario = comentario?.Trim() ?? string.Empty,
            Fecha = DateTime.Now
        });
        return null;
    }
}
