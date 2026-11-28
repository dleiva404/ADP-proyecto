using Microsoft.EntityFrameworkCore;
using SmartProcessAI.Datos;
using SmartProcessAI.Models;

namespace SmartProcessAI.Services;

public class CorreccionService
{
    private readonly AppDbContext _db;

    public CorreccionService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<Correccion>> ListarAsync(int? hallazgoId)
    {
        var consulta = _db.Correcciones
            .Include(c => c.Documento)
            .Include(c => c.CreadaPor)
            .Include(c => c.AprobadaPor)
            .AsQueryable();
        if (hallazgoId != null)
            consulta = consulta.Where(c => c.HallazgoId == hallazgoId);
        return await consulta.OrderByDescending(c => c.FechaCreacion).ToListAsync();
    }

    public async Task<string?> CrearAsync(int hallazgoId, int documentoId, string? descripcion, int usuarioId)
    {
        descripcion = descripcion?.Trim();
        if (string.IsNullOrEmpty(descripcion))
            return "La descripción de la corrección es obligatoria.";

        var hallazgo = await _db.Hallazgos
            .Include(h => h.Auditoria)
            .Include(h => h.Correcciones)
            .FirstOrDefaultAsync(h => h.Id == hallazgoId);
        if (hallazgo == null)
            return "El hallazgo no existe.";
        if (hallazgo.Auditoria?.Estado != EstadosAuditoria.Abierta)
            return "La auditoría no está abierta.";
        if (hallazgo.Estado != EstadosHallazgo.RechazadoPorJefe && hallazgo.Estado != EstadosHallazgo.RechazadoPorGerente)
            return "Solo se pueden corregir hallazgos rechazados.";
        if (hallazgo.Correcciones.Any(c => c.Estado == EstadosCorreccion.PendienteAprobacion))
            return "El hallazgo ya tiene una corrección pendiente de aprobación.";

        var documento = await _db.Documentos
            .Include(d => d.Versiones)
            .FirstOrDefaultAsync(d => d.Id == documentoId);
        if (documento == null)
            return "El documento no existe.";

        var version = documento.Versiones.OrderByDescending(v => v.Numero).FirstOrDefault();
        _db.Correcciones.Add(new Correccion
        {
            HallazgoId = hallazgoId,
            DocumentoId = documentoId,
            VersionDocumentoId = version?.Id,
            Descripcion = descripcion,
            CreadaPorUsuarioId = usuarioId
        });
        await _db.SaveChangesAsync();
        return null;
    }

    public async Task<string?> ResolverAsync(int correccionId, bool aprobar, string rol, int usuarioId)
    {
        var correccion = await _db.Correcciones
            .Include(c => c.Hallazgo).ThenInclude(h => h!.Auditoria)
            .FirstOrDefaultAsync(c => c.Id == correccionId);
        if (correccion == null || correccion.Hallazgo == null)
            return "La corrección no existe.";
        if (correccion.Estado != EstadosCorreccion.PendienteAprobacion)
            return "La corrección ya fue resuelta.";

        var hallazgo = correccion.Hallazgo;
        if (hallazgo.Auditoria?.Estado != EstadosAuditoria.Abierta)
            return "La auditoría no está abierta.";

        bool rechazoJefe = hallazgo.Estado == EstadosHallazgo.RechazadoPorJefe;
        bool rechazoGerente = hallazgo.Estado == EstadosHallazgo.RechazadoPorGerente;
        bool puede = (rechazoJefe && rol == RolesSistema.Jefe) || (rechazoGerente && rol == RolesSistema.Gerente);
        if (!puede)
            return "Esa corrección la resuelve quien rechazó el hallazgo.";

        correccion.Estado = aprobar ? EstadosCorreccion.Aprobada : EstadosCorreccion.Rechazada;
        correccion.AprobadaPorUsuarioId = usuarioId;
        correccion.FechaAprobacion = DateTime.Now;

        if (aprobar)
        {
            hallazgo.Estado = rechazoJefe ? EstadosHallazgo.Pendiente : EstadosHallazgo.EnRevisionGerente;
            _db.Decisiones.Add(new Decision
            {
                HallazgoId = hallazgo.Id,
                UsuarioId = usuarioId,
                Nivel = rol == RolesSistema.Gerente ? NivelesDecision.Gerente : NivelesDecision.Jefe,
                Accion = AccionesDecision.Reactivar,
                Comentario = "Corrección aprobada: " + correccion.Descripcion
            });
        }

        await _db.SaveChangesAsync();
        return null;
    }
}
