using Microsoft.EntityFrameworkCore;
using SmartProcessAI.Datos;
using SmartProcessAI.Models;

namespace SmartProcessAI.Services;

public class DocumentoService
{
    private const long TamanoMaximo = 10 * 1024 * 1024;
    private const int LargoMaximoTipo = 20;
    private static readonly string[] Extensiones = { ".pdf", ".xlsx", ".xls", ".csv", ".docx", ".png", ".jpg", ".jpeg" };

    private readonly AppDbContext _db;
    private readonly string _carpeta;

    public DocumentoService(AppDbContext db, IWebHostEnvironment env)
    {
        _db = db;
        _carpeta = Path.Combine(env.ContentRootPath, "Archivos");
    }

    public async Task<List<Documento>> ListarAsync(int? auditoriaId)
    {
        var consulta = _db.Documentos
            .Include(d => d.Area)
            .Include(d => d.SubidoPor)
            .AsQueryable();

        if (auditoriaId != null)
            consulta = consulta.Where(d => d.AuditoriaId == auditoriaId);

        return await consulta.OrderByDescending(d => d.FechaCarga).ToListAsync();
    }

    public async Task<string?> SubirAsync(IFormFile? archivo, string? tipo, int? areaId, int? auditoriaId, int usuarioId)
    {
        if (archivo == null || archivo.Length == 0)
            return "Selecciona un archivo.";
        if (archivo.Length > TamanoMaximo)
            return "El archivo supera los 10 MB.";

        var nombre = Path.GetFileName(archivo.FileName);
        var extension = Path.GetExtension(nombre).ToLowerInvariant();
        if (!Extensiones.Contains(extension))
            return "Tipo de archivo no permitido.";

        tipo = tipo?.Trim();
        if (string.IsNullOrEmpty(tipo) || tipo.Length > LargoMaximoTipo)
            return "El tipo de documento es obligatorio (máximo 20 caracteres).";

        if (areaId != null && !await _db.Areas.AnyAsync(a => a.Id == areaId))
            return "El área no existe.";

        if (auditoriaId != null)
        {
            var auditoria = await _db.Auditorias.FindAsync(auditoriaId);
            if (auditoria == null)
                return "La auditoría no existe.";
            if (auditoria.Estado != EstadosAuditoria.Abierta)
                return "La auditoría no está abierta.";
        }

        Directory.CreateDirectory(_carpeta);
        var guardado = Guid.NewGuid().ToString("N") + extension;
        using (var flujo = File.Create(Path.Combine(_carpeta, guardado)))
        {
            await archivo.CopyToAsync(flujo);
        }

        var documento = new Documento
        {
            Nombre = nombre.Length > 255 ? nombre[..255] : nombre,
            Tipo = tipo,
            AreaId = areaId,
            AuditoriaId = auditoriaId,
            SubidoPorUsuarioId = usuarioId
        };
        documento.Versiones.Add(new VersionDocumento
        {
            Numero = 1,
            Ruta = guardado,
            CreadaPorUsuarioId = usuarioId
        });

        _db.Documentos.Add(documento);
        await _db.SaveChangesAsync();
        return null;
    }

    public async Task<(string Ruta, string Nombre)?> ObtenerAsync(int id)
    {
        var documento = await _db.Documentos
            .Include(d => d.Versiones)
            .FirstOrDefaultAsync(d => d.Id == id);

        var version = documento?.Versiones.OrderByDescending(v => v.Numero).FirstOrDefault();
        if (documento == null || version == null)
            return null;

        var ruta = Path.Combine(_carpeta, version.Ruta);
        if (!File.Exists(ruta))
            return null;

        return (ruta, documento.Nombre);
    }
}
