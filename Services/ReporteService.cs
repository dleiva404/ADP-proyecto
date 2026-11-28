using System.Text;
using Microsoft.EntityFrameworkCore;
using SmartProcessAI.Datos;
using SmartProcessAI.Models;

namespace SmartProcessAI.Services;

public class ReporteService
{
    private readonly AppDbContext _db;

    public ReporteService(AppDbContext db)
    {
        _db = db;
    }

    private async Task<List<Hallazgo>> HallazgosAsync(int? auditoriaId)
    {
        var consulta = _db.Hallazgos
            .Include(h => h.Auditoria).ThenInclude(a => a!.Proceso)
            .Include(h => h.Area)
            .Include(h => h.Regla)
            .Include(h => h.Recomendaciones)
            .Include(h => h.Decisiones).ThenInclude(d => d.Usuario)
            .AsQueryable();
        if (auditoriaId != null)
            consulta = consulta.Where(h => h.AuditoriaId == auditoriaId);
        return await consulta.OrderByDescending(h => h.Fecha).ToListAsync();
    }

    public async Task<ResumenReporte> ResumenAsync(int? auditoriaId)
    {
        var lista = await HallazgosAsync(auditoriaId);
        return new ResumenReporte
        {
            Total = lista.Count,
            PorEstado = lista.GroupBy(h => h.Estado).ToDictionary(g => g.Key, g => g.Count()),
            PorRiesgo = lista.GroupBy(h => h.Riesgo).ToDictionary(g => g.Key, g => g.Count()),
            MinutosAhorradosMes = lista
                .Where(h => h.Estado == EstadosHallazgo.Aprobado)
                .Sum(h => h.Recomendaciones.Sum(r => r.TiempoAhorradoMin))
        };
    }

    public async Task<byte[]> CsvHallazgosAsync(int? auditoriaId)
    {
        var lista = await HallazgosAsync(auditoriaId);
        var sb = new StringBuilder();
        sb.AppendLine("Id,Fecha,Proceso,Area,Riesgo,Estado,Origen,Ahorro min por mes,Descripcion,Ultima decision,Comentario");
        foreach (var h in lista)
        {
            var ultima = h.Decisiones.OrderByDescending(d => d.Fecha).FirstOrDefault();
            string origen = h.Regla != null ? "Regla " + h.Regla.Referencia : "IA";
            string decision = ultima == null ? "" : $"{ultima.Accion} ({ultima.Nivel}) por {ultima.Usuario?.Nombre}";
            var campos = new[]
            {
                h.Id.ToString(),
                h.Fecha.ToString("yyyy-MM-dd"),
                h.Auditoria?.Proceso?.Nombre,
                h.Area?.Nombre,
                h.Riesgo,
                h.Estado,
                origen,
                h.Recomendaciones.Sum(r => r.TiempoAhorradoMin).ToString(),
                h.Descripcion,
                decision,
                ultima?.Comentario
            };
            sb.AppendLine(string.Join(",", campos.Select(Campo)));
        }
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    private static string Campo(string? valor)
    {
        valor ??= string.Empty;
        if (valor.Length > 0 && "=+-@".Contains(valor[0]))
            valor = "'" + valor;
        return "\"" + valor.Replace("\"", "\"\"") + "\"";
    }
}
