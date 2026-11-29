using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartProcessAI.Models;
using SmartProcessAI.Services;

namespace SmartProcessAI.Controllers
{
    [Authorize]
    public class CorreccionesController : Controller
    {
        private const string RolesConsulta = RolesSistema.Auditor + "," + RolesSistema.Jefe + "," + RolesSistema.Gerente;

        private readonly CorreccionService _servicio;

        public CorreccionesController(CorreccionService servicio)
        {
            _servicio = servicio;
        }

        private int UsuarioActualId()
        {
            return int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        }

        private void Resultado(string? error, string exito)
        {
            if (error == null)
                TempData["Aviso"] = exito;
            else
                TempData["Error"] = error;
        }

        [HttpGet("correcciones/datos")]
        [Authorize(Roles = RolesConsulta)]
        public async Task<IActionResult> Datos(int? hallazgoId)
        {
            var lista = await _servicio.ListarAsync(hallazgoId);
            return Json(lista.Select(c => new
            {
                c.Id,
                c.HallazgoId,
                c.DocumentoId,
                Documento = c.Documento?.Nombre,
                c.Descripcion,
                c.Estado,
                CreadaPor = c.CreadaPor?.Nombre,
                c.FechaCreacion,
                AprobadaPor = c.AprobadaPor?.Nombre,
                c.FechaAprobacion
            }));
        }

        [HttpPost("correcciones/crear")]
        [Authorize(Roles = RolesSistema.Auditor)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Crear(int hallazgoId, int documentoId, string? descripcion)
        {
            var error = await _servicio.CrearAsync(hallazgoId, documentoId, descripcion, UsuarioActualId());
            Resultado(error, "La corrección se envió para su aprobación.");
            return RedirectToAction("Hallazgos", "Home", new { id = hallazgoId });
        }

        [HttpPost("correcciones/resolver")]
        [Authorize(Roles = RolesSistema.JefeOGerente)]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Resolver(int id, bool aprobar, int? hallazgoId)
        {
            string rol = User.IsInRole(RolesSistema.Gerente) ? RolesSistema.Gerente : RolesSistema.Jefe;
            var error = await _servicio.ResolverAsync(id, aprobar, rol, UsuarioActualId());
            Resultado(error, aprobar ? "La corrección se aprobó." : "La corrección se rechazó.");
            return RedirectToAction("Hallazgos", "Home", new { id = hallazgoId });
        }
    }
}
