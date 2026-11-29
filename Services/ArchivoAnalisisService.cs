using Microsoft.EntityFrameworkCore;
using SmartProcessAI.Datos;
using SmartProcessAI.Models;

namespace SmartProcessAI.Services;

// analiza un documento cargado y registra hallazgos con las reglas R-04, R-05 y R-06
public class ArchivoAnalisisService
{
    private const int MaximoHallazgos = 50;

    private readonly AppDbContext _db;
    private readonly DocumentoService _documentos;
    private readonly AnalizadoresFormato _analizadores;

    public ArchivoAnalisisService(AppDbContext db, DocumentoService documentos, AnalizadoresFormato analizadores)
    {
        _db = db;
        _documentos = documentos;
        _analizadores = analizadores;
    }

    private static readonly (string Referencia, string Nombre, string Condicion, string Mensaje)[] ReglasNuevas =
    {
        ("R-04", "Diferencia en arqueo de fondos",
            "El total de fondos comprobados debe ser igual al total de fondos a comprobar",
            "El arqueo presenta diferencia entre los fondos comprobados y los fondos a comprobar."),
        ("R-05", "Diferencia en conteo de inventario",
            "La cantidad contada debe ser igual a la existencia del sistema",
            "El conteo físico presenta diferencia contra la existencia registrada."),
        ("R-06", "Respuesta de riesgo en checklist de recepción de puesto",
            "Las preguntas críticas del F-AUDIO-008 no deben tener respuestas de riesgo",
            "El checklist de recepción de puesto contiene una respuesta que requiere seguimiento.")
    };

    public async Task<(string? Error, string Mensaje)> AnalizarAsync(int documentoId, int usuarioId)
    {
        var documento = await _db.Documentos
            .Include(d => d.Auditoria).ThenInclude(a => a!.Proceso)
            .FirstOrDefaultAsync(d => d.Id == documentoId);
        if (documento == null)
            return ("El documento no existe.", "");
        if (documento.Auditoria == null)
            return ("El documento no está asociado a una auditoría.", "");
        if (documento.Auditoria.Estado != EstadosAuditoria.Abierta)
            return ("La auditoría no está abierta.", "");

        var archivo = await _documentos.ObtenerAsync(documentoId);
        if (archivo == null || !File.Exists(archivo.Value.Ruta))
            return ("No se encontró el archivo en el servidor.", "");

        var analisis = _analizadores.Analizar(archivo.Value.Ruta, archivo.Value.Nombre);
        if (analisis.Formato == null)
            return (null, "El archivo no tiene un formato reconocido por el sistema; se conserva solo como evidencia.");
        if (analisis.Detectados.Count == 0)
            return (null, $"Formato {analisis.Formato}: no se detectaron diferencias.");

        await AsegurarReglasAsync();
        var reglas = await _db.Reglas.Where(r => r.Activa).ToListAsync();
        var existentes = await _db.Hallazgos
            .Where(h => h.AuditoriaId == documento.AuditoriaId)
            .Select(h => h.Descripcion).ToListAsync();

        int creados = 0, repetidos = 0, omitidos = 0;
        foreach (var d in analisis.Detectados)
        {
            var regla = reglas.FirstOrDefault(r => r.Referencia.Contains(d.Resultado.Referencia));
            if (regla == null)
                continue;
            if (creados >= MaximoHallazgos)
            {
                omitidos++;
                continue;
            }

            var texto = $"[{documento.Nombre}] {d.Resultado.Mensaje}";
            if (existentes.Contains(texto))
            {
                repetidos++;
                continue;
            }

            var hallazgo = new Hallazgo
            {
                Descripcion = texto,
                Riesgo = d.Riesgo,
                Estado = EstadosHallazgo.Pendiente,
                AuditoriaId = documento.AuditoriaId!.Value,
                ReglaId = regla.Id,
                UsuarioId = usuarioId,
                AreaId = documento.AreaId ?? documento.Auditoria.Proceso?.AreaId
            };
            hallazgo.Recomendaciones.Add(new Recomendacion
            {
                Descripcion = $"Corregir según la regla {d.Resultado.Referencia}: {regla.Condicion}.",
                Prioridad = d.Riesgo,
                GeneradaPorIA = false,
                EstadoRevision = "Pendiente",
                Comentario = string.Empty
            });
            _db.Hallazgos.Add(hallazgo);
            existentes.Add(texto);
            creados++;
        }

        if (creados > 0)
            await _db.SaveChangesAsync();

        var mensaje = $"Formato {analisis.Formato}: {creados} hallazgo(s) nuevo(s)";
        if (repetidos > 0) mensaje += $", {repetidos} ya registrado(s)";
        if (omitidos > 0) mensaje += $", {omitidos} omitido(s) por el límite de {MaximoHallazgos} por análisis";
        return (null, mensaje + ".");
    }

    // crea las reglas R-04, R-05 y R-06 si la base de datos aún no las tiene
    private async Task AsegurarReglasAsync()
    {
        var reglas = await _db.Reglas.ToListAsync();
        bool cambios = false;
        foreach (var n in ReglasNuevas)
        {
            if (reglas.Any(r => r.Referencia.Contains(n.Referencia)))
                continue;
            _db.Reglas.Add(new Regla
            {
                Nombre = n.Nombre,
                Condicion = n.Condicion,
                Mensaje = n.Mensaje,
                Referencia = n.Referencia,
                Activa = true
            });
            cambios = true;
        }
        if (cambios)
            await _db.SaveChangesAsync();
    }
}
