using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartProcessAI.Models;
using SmartProcessAI.Services;

namespace SmartProcessAI.Controllers
{
    [Authorize(Roles = RolesSistema.Auditor + "," + RolesSistema.Jefe)]
    public class ReglasController : Controller
    {
        private readonly RevisorReglasService _servicio;

        public ReglasController(RevisorReglasService servicio)
        {
            _servicio = servicio;
        }

        private int UsuarioActualId()
        {
            return int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        }

        [HttpPost("reglas/revisar")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Revisar(int auditoriaId)
        {
            var (error, creados) = await _servicio.RevisarAsync(auditoriaId, UsuarioActualId());
            if (error != null)
                TempData["Error"] = error;
            else if (creados == 0)
                TempData["Aviso"] = "La revisión no encontró incumplimientos nuevos.";
            else
                TempData["Aviso"] = $"La revisión generó {creados} hallazgos por reglas.";
            return RedirectToAction("Hallazgos", "Home", new { auditoriaId });
        }
    }
}
