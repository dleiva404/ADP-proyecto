using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartProcessAI.Datos;
using SmartProcessAI.Models;
using SmartProcessAI.Services;
using SmartProcessAI.ViewModels;

namespace SmartProcessAI.Controllers
{
    [Authorize]
    public class DocumentosController : Controller
    {
        private const string RolesConsulta = RolesSistema.Auditor + "," + RolesSistema.Jefe + "," + RolesSistema.Gerente;
        private const string RolesCarga = RolesSistema.Auditor + "," + RolesSistema.Jefe;

        private readonly DocumentoService _servicio;
        private readonly AppDbContext _db;
        private readonly ArchivoAnalisisService _analisis;

        public DocumentosController(DocumentoService servicio, AppDbContext db, ArchivoAnalisisService analisis)
        {
            _servicio = servicio;
            _db = db;
            _analisis = analisis;
        }

        private int UsuarioActualId()
        {
            return int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        }

        [HttpGet("documentos")]
        [Authorize(Roles = RolesConsulta)]
        public async Task<IActionResult> Index(int? auditoriaId)
        {
            var documentos = await _servicio.ListarAsync(auditoriaId);
            return View(new DocumentosViewModel
            {
                Documentos = documentos,
                AuditoriaId = auditoriaId,
                Auditorias = await _db.Auditorias.Include(a => a.Proceso)
                    .OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Id).ToListAsync(),
                Areas = await _db.Areas.OrderBy(a => a.Nombre).ToListAsync()
            });
        }

        [HttpGet("documentos/datos")]
        [Authorize(Roles = RolesConsulta)]
        public async Task<IActionResult> Datos(int? auditoriaId)
        {
            var lista = await _servicio.ListarAsync(auditoriaId);
            return Json(lista.Select(d => new
            {
                d.Id,
                d.Nombre,
                d.Tipo,
                Area = d.Area?.Nombre,
                d.AuditoriaId,
                SubidoPor = d.SubidoPor?.Nombre,
                d.FechaCarga
            }));
        }

        [HttpPost("documentos/subir")]
        [Authorize(Roles = RolesCarga)]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(30 * 1024 * 1024)]
        public async Task<IActionResult> Subir(IFormFile? archivo, string? tipo, int? areaId, int? auditoriaId, int? hallazgoId)
        {
            var (error, documentoId) = await _servicio.SubirConIdAsync(archivo, tipo, areaId, auditoriaId, UsuarioActualId());
            if (error != null)
            {
                TempData["Error"] = error;
            }
            else
            {
                var aviso = "El documento se cargó correctamente.";

                // los PDF y Excel de una auditoría se analizan en cuanto se suben
                var extension = Path.GetExtension(archivo!.FileName).ToLowerInvariant();
                if (auditoriaId != null && documentoId != null && (extension == ".pdf" || extension == ".xlsx"))
                {
                    var (errorAnalisis, mensaje) = await _analisis.AnalizarAsync(documentoId.Value, UsuarioActualId());
                    aviso += " " + (errorAnalisis ?? mensaje);
                }

                TempData["Aviso"] = aviso;
            }

            if (hallazgoId != null)
                return RedirectToAction("Hallazgos", "Home", new { id = hallazgoId });

            return RedirectToAction(nameof(Index), new { auditoriaId });
        }

        [HttpPost("documentos/analizar")]
        [Authorize(Roles = RolesCarga)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Analizar(int id, int? auditoriaId)
        {
            var (error, mensaje) = await _analisis.AnalizarAsync(id, UsuarioActualId());
            if (error != null)
                TempData["Error"] = error;
            else
                TempData["Aviso"] = mensaje;

            return RedirectToAction(nameof(Index), new { auditoriaId });
        }

        [HttpGet("documentos/descargar/{id:int}")]
        [Authorize(Roles = RolesConsulta)]
        public async Task<IActionResult> Descargar(int id)
        {
            var archivo = await _servicio.ObtenerAsync(id);
            if (archivo == null)
                return NotFound();

            return PhysicalFile(archivo.Value.Ruta, "application/octet-stream", archivo.Value.Nombre);
        }
    }
}
