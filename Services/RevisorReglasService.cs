using Microsoft.EntityFrameworkCore;
using SmartProcessAI.Datos;
using SmartProcessAI.Models;

namespace SmartProcessAI.Services;

public class RevisorReglasService
{
    private readonly MotorReglasService _motor;
    private readonly AppDbContext _db;

    public RevisorReglasService(MotorReglasService motor, AppDbContext db)
    {
        _motor = motor;
        _db = db;
    }

    public async Task<(string? Error, int Creados)> RevisarAsync(int auditoriaId, int usuarioId)
    {
        var auditoria = await _db.Auditorias
            .Include(a => a.Proceso)
            .Include(a => a.Hallazgos)
            .FirstOrDefaultAsync(a => a.Id == auditoriaId);
        if (auditoria == null)
            return ("La auditoría no existe.", 0);
        if (auditoria.Estado != EstadosAuditoria.Abierta)
            return ("La auditoría no está abierta.", 0);

        var reglas = await _db.Reglas.Where(r => r.Activa).ToListAsync();

        var revisiones = new List<(ResultadoRegla Resultado, string Texto)>();
        foreach (var venta in MuestrasReglas.Ventas())
        {
            var resultado = _motor.ValidarTipoDocumento(venta.TipoCliente, venta.TipoDocumento);
            revisiones.Add((resultado, $"{venta.Descripcion}: {resultado.Mensaje}"));
        }
        foreach (var compra in MuestrasReglas.Compras())
        {
            var resultado = _motor.ValidarClasificacionCompra(compra);
            revisiones.Add((resultado, resultado.Mensaje));
        }

        int creados = 0;
        foreach (var (resultado, texto) in revisiones)
        {
            if (resultado.Cumple)
                continue;

            var regla = reglas.FirstOrDefault(r => r.Referencia.Contains(resultado.Referencia));
            if (regla == null)
                continue;

            if (auditoria.Hallazgos.Any(h => h.Descripcion == texto))
                continue;

            string riesgo = resultado.Referencia == "R-03" ? "Alto" : "Medio";
            var hallazgo = new Hallazgo
            {
                Descripcion = texto,
                Riesgo = riesgo,
                Estado = EstadosHallazgo.Pendiente,
                AuditoriaId = auditoria.Id,
                ReglaId = regla.Id,
                UsuarioId = usuarioId,
                AreaId = auditoria.Proceso?.AreaId
            };
            hallazgo.Recomendaciones.Add(new Recomendacion
            {
                Descripcion = $"Corregir según la regla {resultado.Referencia}: {regla.Condicion}.",
                Prioridad = riesgo,
                GeneradaPorIA = false,
                EstadoRevision = "Pendiente",
                Comentario = string.Empty
            });
            _db.Hallazgos.Add(hallazgo);
            creados++;
        }

        if (creados > 0)
            await _db.SaveChangesAsync();
        return (null, creados);
    }
}
