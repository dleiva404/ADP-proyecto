using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartProcessAI.Models;
using SmartProcessAI.Services;

namespace SmartProcessAI.Controllers
{
    [Authorize]
    public class DocumentosController : Controller
    {
        private const string RolesConsulta = RolesSistema.Auditor + "," + RolesSistema.Jefe + "," + RolesSistema.Gerente;
        private const string RolesCarga = RolesSistema.Auditor + "," + RolesSistema.Jefe;

        private readonly DocumentoService _servicio;

        public DocumentosController(DocumentoService servicio)
        {
            _servicio = servicio;
        }

        private int UsuarioActualId()
        {
            return int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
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
        [RequestSizeLimit(11 * 1024 * 1024)]
        public async Task<IActionResult> Subir(IFormFile? archivo, string? tipo, int? areaId, int? auditoriaId)
        {
            var error = await _servicio.SubirAsync(archivo, tipo, areaId, auditoriaId, UsuarioActualId());
            if (error == null)
                TempData["Aviso"] = "El documento se cargó correctamente.";
            else
                TempData["Error"] = error;

            return RedirectToAction(nameof(Datos), new { auditoriaId });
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
