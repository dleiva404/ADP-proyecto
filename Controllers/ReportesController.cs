using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartProcessAI.Models;
using SmartProcessAI.Services;

namespace SmartProcessAI.Controllers
{
    [Authorize(Roles = RolesSistema.Auditor + "," + RolesSistema.Jefe + "," + RolesSistema.Gerente)]
    public class ReportesController : Controller
    {
        private readonly ReporteService _servicio;

        public ReportesController(ReporteService servicio)
        {
            _servicio = servicio;
        }

        [HttpGet("reportes/resumen")]
        public async Task<IActionResult> Resumen(int? auditoriaId)
        {
            return Json(await _servicio.ResumenAsync(auditoriaId));
        }

        [HttpGet("reportes/hallazgos.csv")]
        public async Task<IActionResult> HallazgosCsv(int? auditoriaId)
        {
            var bytes = await _servicio.CsvHallazgosAsync(auditoriaId);
            return File(bytes, "text/csv", $"reporte-hallazgos-{DateTime.Now:yyyyMMdd}.csv");
        }
    }
}
