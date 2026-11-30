using System.Diagnostics;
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
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly AppDbContext _db;
        private readonly AnalizadorTareaService _analizador;

        public HomeController(ILogger<HomeController> logger, AppDbContext db, AnalizadorTareaService analizador)
        {
            _logger = logger;
            _db = db;
            _analizador = analizador;
        }

        private int UsuarioActualId()
        {
            return int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        }

        [Route("panel")]
        public async Task<IActionResult> Index()
        {
            // abiertos: los que esperan decisión del Jefe o del Gerente
            var abiertos = _db.Hallazgos.Where(h => h.Estado == EstadosHallazgo.Pendiente
                || h.Estado == EstadosHallazgo.EnRevisionGerente);

            // por revisar: lo que le toca decidir al rol que está viendo el panel
            var porRevisar = abiertos;
            if (User.IsInRole(RolesSistema.Jefe))
                porRevisar = _db.Hallazgos.Where(h => h.Estado == EstadosHallazgo.Pendiente);
            else if (User.IsInRole(RolesSistema.Gerente))
                porRevisar = _db.Hallazgos.Where(h => h.Estado == EstadosHallazgo.EnRevisionGerente);

            var vm = new PanelViewModel
            {
                Auditorias = await _db.Auditorias.CountAsync(),
                Abiertos = await abiertos.CountAsync(),
                Criticos = await _db.Hallazgos.CountAsync(h => h.Riesgo == "Critico"),
                PorRevisar = await porRevisar.CountAsync(),
                Bajo = await _db.Hallazgos.CountAsync(h => h.Riesgo == "Bajo"),
                Medio = await _db.Hallazgos.CountAsync(h => h.Riesgo == "Medio"),
                Alto = await _db.Hallazgos.CountAsync(h => h.Riesgo == "Alto"),
                Critico = await _db.Hallazgos.CountAsync(h => h.Riesgo == "Critico"),
                Recientes = await _db.Hallazgos
                    .Include(h => h.Tarea).ThenInclude(t => t!.Proceso)
                    .Include(h => h.Auditoria).ThenInclude(a => a!.Proceso)
                    .OrderByDescending(h => h.Fecha)
                    .Take(5)
                    .ToListAsync()
            };
            return View(vm);
        }

        private async Task<TareaFormViewModel> ConProcesos(TareaFormViewModel vm)
        {
            vm.Procesos = await _db.Procesos.Include(p => p.Area).OrderBy(p => p.Nombre).ToListAsync();
            vm.Areas = await _db.Areas.OrderBy(a => a.Nombre).ToListAsync();
            return vm;
        }

        [HttpGet("tareas/registrar")]
        [Authorize(Roles = "Auditor")]
        public async Task<IActionResult> CargarDatos()
        {
            return View(await ConProcesos(new TareaFormViewModel()));
        }

        [HttpPost("tareas/registrar")]
        [Authorize(Roles = "Auditor")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CargarDatos(TareaFormViewModel form)
        {
            var tarea = new Tarea
            {
                Puesto = form.Puesto ?? string.Empty,
                Descripcion = form.Descripcion ?? string.Empty,
                TiempoMinutos = form.TiempoMinutos,
                FrecuenciaMensual = form.FrecuenciaMensual,
                NumeroPasos = form.NumeroPasos,
                Herramientas = form.Herramientas ?? string.Empty,
                EsManual = form.EsManual,
                ProcesoId = form.ProcesoId
            };

            var errores = ValidadorTarea.Validar(tarea);
            var proceso = tarea.ProcesoId > 0 ? await _db.Procesos.FindAsync(tarea.ProcesoId) : null;
            if (tarea.ProcesoId > 0 && proceso == null)
                errores.Add("El proceso seleccionado no existe.");

            if (errores.Count > 0 || proceso == null)
            {
                form.Errores = errores;
                return View(await ConProcesos(form));
            }

            tarea.AreaId = proceso.AreaId;

            int usuarioId = UsuarioActualId();

            // se usa la auditoría abierta del proceso, o se crea una nueva
            var auditoria = await _db.Auditorias
                .FirstOrDefaultAsync(a => a.ProcesoId == proceso.Id && a.Estado == "Abierta");
            if (auditoria == null)
            {
                auditoria = new Auditoria
                {
                    Estado = "Abierta",
                    Fecha = DateTime.Now,
                    EmpresaId = proceso.EmpresaId,
                    ProcesoId = proceso.Id,
                    AuditorId = usuarioId
                };
                _db.Auditorias.Add(auditoria);
            }

            _db.Tareas.Add(tarea);

            var hallazgo = _analizador.AnalizarTarea(tarea, auditoria, usuarioId);
            if (hallazgo != null)
            {
                hallazgo.AreaId = proceso.AreaId;
                _db.Hallazgos.Add(hallazgo);
            }

            // un solo SaveChanges: se guarda todo o no se guarda nada
            await _db.SaveChangesAsync();

            if (hallazgo == null)
            {
                TempData["Aviso"] = "La tarea se guardó. Como no es manual, no genera hallazgos.";
                return RedirectToAction(nameof(Hallazgos));
            }

            return RedirectToAction(nameof(Hallazgos), new { id = hallazgo.Id });
        }

        [Route("hallazgos")]
        public async Task<IActionResult> Hallazgos(int? id, int? auditoriaId, string? estado)
        {
            var consulta = _db.Hallazgos
                .Include(h => h.Tarea).ThenInclude(t => t!.Proceso)
                .Include(h => h.Area)
                .Include(h => h.Auditoria).ThenInclude(a => a!.Proceso)
                .Include(h => h.Regla)
                .Include(h => h.Recomendaciones)
                .Include(h => h.Decisiones).ThenInclude(d => d.Usuario).ThenInclude(u => u!.Rol)
                .Include(h => h.Correcciones).ThenInclude(c => c.Documento)
                .Include(h => h.Correcciones).ThenInclude(c => c.CreadaPor)
                .AsQueryable();

            // viene desde "Registro de auditoría" -> solo los hallazgos de esa auditoría
            if (auditoriaId.HasValue)
                consulta = consulta.Where(h => h.AuditoriaId == auditoriaId.Value);

            // filtro por nivel del flujo (Jefe -> Gerente)
            consulta = estado switch
            {
                "jefe" => consulta.Where(h => h.Estado == EstadosHallazgo.Pendiente),
                "gerente" => consulta.Where(h => h.Estado == EstadosHallazgo.EnRevisionGerente),
                "aprobados" => consulta.Where(h => h.Estado == EstadosHallazgo.Aprobado),
                "rechazados" => consulta.Where(h => h.Estado == EstadosHallazgo.RechazadoPorJefe
                                                 || h.Estado == EstadosHallazgo.RechazadoPorGerente),
                _ => consulta
            };
            if (estado is not ("jefe" or "gerente" or "aprobados" or "rechazados"))
                estado = "todos";

            var lista = await consulta.OrderByDescending(h => h.Fecha).ToListAsync();

            var seleccionado = lista.FirstOrDefault(h => h.Id == id) ?? lista.FirstOrDefault();
            var documentos = seleccionado == null
                ? new List<Documento>()
                : await _db.Documentos
                    .Include(d => d.SubidoPor)
                    .Where(d => d.AuditoriaId == seleccionado.AuditoriaId)
                    .OrderByDescending(d => d.FechaCarga)
                    .ToListAsync();

            return View(new HallazgosViewModel
            {
                Lista = lista,
                Seleccionado = seleccionado,
                Documentos = documentos,
                Filtro = estado,
                AuditoriaId = auditoriaId
            });
        }

        // Registro de auditoría: listado de auditorías con proceso, empresa, fecha y estado
        [Route("auditorias")]
        public async Task<IActionResult> RegistroAuditoria(string? filtro)
        {
            var consulta = _db.Auditorias
                .Include(a => a.Proceso)
                .Include(a => a.Empresa)
                .AsQueryable();

            // en la base el estado abierto se guarda como "Abierta"; en pantalla se muestra "En curso"
            if (filtro == "en-curso")
                consulta = consulta.Where(a => a.Estado == "Abierta");
            else if (filtro == "cerradas")
                consulta = consulta.Where(a => a.Estado == "Cerrada");
            else
                filtro = "todas";

            var vm = new RegistroAuditoriaViewModel
            {
                Filtro = filtro,
                Auditorias = await consulta.OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Id).ToListAsync()
            };
            return View(vm);
        }

        [HttpPost("hallazgos/decidir")]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = RolesSistema.JefeOGerente)]
        public async Task<IActionResult> Decidir(int id, string decision, string? comentario)
        {
            var hallazgo = await _db.Hallazgos
                .Include(h => h.Auditoria)
                .Include(h => h.Recomendaciones)
                .Include(h => h.Decisiones)
                .FirstOrDefaultAsync(h => h.Id == id);
            if (hallazgo == null)
                return NotFound();

            string rol = User.IsInRole(RolesSistema.Gerente) ? RolesSistema.Gerente : RolesSistema.Jefe;
            string accion = decision switch
            {
                "aprobar" => AccionesDecision.Aprobar,
                "rechazar" or "descartar" => AccionesDecision.Rechazar,
                "reactivar" => AccionesDecision.Reactivar,
                _ => ""
            };

            var error = FlujoAprobacion.Aplicar(hallazgo, rol, accion, comentario, UsuarioActualId());
            if (error != null)
            {
                TempData["Error"] = error;
                return RedirectToAction(nameof(Hallazgos), new { id });
            }

            if (rol == RolesSistema.Jefe)
            {
                foreach (var r in hallazgo.Recomendaciones)
                {
                    r.EstadoRevision = accion == AccionesDecision.Aprobar ? "Aprobada" : "Descartada";
                    r.FechaRevision = DateTime.Now;
                    r.Comentario = comentario?.Trim() ?? string.Empty;
                    r.RevisadoPorUsuarioId = UsuarioActualId();
                }
            }

            await _db.SaveChangesAsync();
            TempData["Aviso"] = hallazgo.Estado switch
            {
                EstadosHallazgo.EnRevisionGerente when accion == AccionesDecision.Reactivar => "El hallazgo se reactivó y volvió a revisión del Gerente.",
                EstadosHallazgo.EnRevisionGerente => "Aprobado por el Jefe. El hallazgo pasó a revisión del Gerente.",
                EstadosHallazgo.Aprobado => "El hallazgo quedó aprobado.",
                _ => "El hallazgo se rechazó."
            };
            return RedirectToAction(nameof(Hallazgos), new { id });
        }

        // Cierre de auditoría: solo Jefatura (quien ya decide sobre los hallazgos)
        [HttpPost("auditorias/cerrar")]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = RolesSistema.JefeOGerente)]
        public async Task<IActionResult> CerrarAuditoria(int id)
        {
            var auditoria = await _db.Auditorias
                .Include(a => a.Hallazgos)
                .FirstOrDefaultAsync(a => a.Id == id);
            if (auditoria == null)
                return NotFound();

            if (auditoria.Estado == "Cerrada")
            {
                TempData["Aviso"] = "La auditoría ya estaba cerrada.";
            }
            else if (auditoria.Hallazgos.Any(h => h.Estado == EstadosHallazgo.Pendiente || h.Estado == EstadosHallazgo.EnRevisionGerente))
            {
                TempData["Error"] = "No se puede cerrar: aún hay hallazgos sin decisión final.";
            }
            else
            {
                auditoria.Estado = "Cerrada";
                await _db.SaveChangesAsync();
                TempData["Aviso"] = "La auditoría se cerró correctamente.";
            }
            return RedirectToAction(nameof(RegistroAuditoria));
        }

        [HttpPost("auditorias/reabrir")]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = RolesSistema.Gerente)]
        public async Task<IActionResult> ReabrirAuditoria(int id)
        {
            var auditoria = await _db.Auditorias.FirstOrDefaultAsync(a => a.Id == id);
            if (auditoria == null)
                return NotFound();

            if (auditoria.Estado != EstadosAuditoria.Cerrada)
            {
                TempData["Aviso"] = "Solo se puede reabrir una auditoría cerrada.";
            }
            else
            {
                auditoria.Estado = EstadosAuditoria.Abierta;
                await _db.SaveChangesAsync();
                TempData["Aviso"] = "La auditoría se reabrió correctamente.";
            }
            return RedirectToAction(nameof(RegistroAuditoria));
        }

        [Route("historial")]
        public async Task<IActionResult> Historial()
        {
            var decisiones = await _db.Recomendaciones
                .Include(r => r.Hallazgo)
                .Include(r => r.RevisadoPor).ThenInclude(u => u!.Rol)
                .Where(r => r.EstadoRevision != "Pendiente")
                .OrderByDescending(r => r.FechaRevision)
                .ToListAsync();
            var movimientos = await _db.Decisiones
                .Include(d => d.Hallazgo)
                .Include(d => d.Usuario).ThenInclude(u => u!.Rol)
                .OrderByDescending(d => d.Fecha)
                .ToListAsync();
            return View(new HistorialViewModel { Decisiones = decisiones, Movimientos = movimientos });
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [AllowAnonymous]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
