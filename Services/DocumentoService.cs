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
        var (error, _) = await SubirConIdAsync(archivo, tipo, areaId, auditoriaId, usuarioId);
        return error;
    }

    // igual que SubirAsync, pero además devuelve el Id del documento guardado
    public async Task<(string? Error, int? Id)> SubirConIdAsync(IFormFile? archivo, string? tipo, int? areaId, int? auditoriaId, int usuarioId)
    {
        if (archivo == null || archivo.Length == 0)
            return ("Selecciona un archivo.", null);
        if (archivo.Length > TamanoMaximo)
            return ("El archivo supera los 10 MB.", null);

        var nombre = Path.GetFileName(archivo.FileName);
        var extension = Path.GetExtension(nombre).ToLowerInvariant();
        if (!Extensiones.Contains(extension))
            return ("Tipo de archivo no permitido.", null);
        if (!await ContenidoCoincideAsync(archivo, extension))
            return ("El contenido del archivo no corresponde a su extensión.", null);

        tipo = tipo?.Trim();
        if (string.IsNullOrEmpty(tipo) || tipo.Length > LargoMaximoTipo)
            return ("El tipo de documento es obligatorio (máximo 20 caracteres).", null);

        if (areaId != null && !await _db.Areas.AnyAsync(a => a.Id == areaId))
            return ("El área no existe.", null);

        if (auditoriaId != null)
        {
            var auditoria = await _db.Auditorias.FindAsync(auditoriaId);
            if (auditoria == null)
                return ("La auditoría no existe.", null);
            if (auditoria.Estado != EstadosAuditoria.Abierta)
                return ("La auditoría no está abierta.", null);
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
        return (null, documento.Id);
    }

    // revisa los primeros bytes del archivo para confirmar que es lo que dice su extensión
    private static async Task<bool> ContenidoCoincideAsync(IFormFile archivo, string extension)
    {
        var inicio = new byte[512];
        int leidos;
        using (var flujo = archivo.OpenReadStream())
        {
            leidos = await flujo.ReadAsync(inicio.AsMemory(0, inicio.Length));
        }
        return FirmaValida(inicio.AsSpan(0, leidos), extension);
    }

    private static bool FirmaValida(ReadOnlySpan<byte> bytes, string extension)
    {
        return extension switch
        {
            ".pdf" => bytes.StartsWith("%PDF"u8),
            ".xlsx" or ".docx" => bytes.StartsWith(new byte[] { 0x50, 0x4B, 0x03, 0x04 }),
            ".xls" => bytes.StartsWith(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }),
            ".png" => bytes.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            ".jpg" or ".jpeg" => bytes.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }),
            ".csv" => !bytes.Contains((byte)0),
            _ => false
        };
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
