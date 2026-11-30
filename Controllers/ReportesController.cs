using System.IO.Compression;
using System.Security;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartProcessAI.Datos;
using SmartProcessAI.Models;
using SmartProcessAI.Services;
using SmartProcessAI.ViewModels;

namespace SmartProcessAI.Controllers
{
    // RF-05: reportes con gráfica y exportación (vista 11)
    // Los emiten el Auditor, el Jefe y el Gerente; el Administrador de TI no ve datos de auditoría.
    // Pantalla /reportes (José) + resumen JSON y CSV de hallazgos (ReporteService, David).
    [Authorize(Roles = RolesSistema.Auditor + "," + RolesSistema.JefeOGerente)]
    public class ReportesController : Controller
    {
        private readonly AppDbContext _db;
        private readonly ReporteService _servicio;

        public ReportesController(AppDbContext db, ReporteService servicio)
        {
            _db = db;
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

        private static bool EsRechazado(string estado) =>
            estado == EstadosHallazgo.RechazadoPorJefe || estado == EstadosHallazgo.RechazadoPorGerente;

        [HttpGet("reportes")]
        public async Task<IActionResult> Index(DateTime? desde, DateTime? hasta, int? areaId,
            bool resumen = false, bool aprobadas = false, bool rechazados = false,
            bool historial = false, bool enviado = false)
        {
            var vm = await ArmarReporte(desde, hasta, areaId, resumen, aprobadas, rechazados, historial, enviado);
            if (TempData["Error"] is string error)
                ViewData["Error"] = error;
            return View(vm);
        }

        // formato: "pdf" abre una página lista para imprimir o guardar como PDF;
        // "excel" descarga un .xlsx con una hoja por sección
        [HttpGet("reportes/exportar")]
        public async Task<IActionResult> Exportar(string formato, DateTime? desde, DateTime? hasta, int? areaId,
            bool resumen = false, bool aprobadas = false, bool rechazados = false, bool historial = false)
        {
            var vm = await ArmarReporte(desde, hasta, areaId, resumen, aprobadas, rechazados, historial, enviado: true);

            if (!vm.IncluirResumen && !vm.IncluirAprobadas && !vm.IncluirRechazados && !vm.IncluirHistorial)
            {
                TempData["Error"] = "Selecciona al menos un contenido para el reporte.";
                return RedirectToAction(nameof(Index), new { desde = vm.Desde.ToString("yyyy-MM-dd"), hasta = vm.Hasta.ToString("yyyy-MM-dd"), areaId });
            }

            if (formato == "excel")
            {
                string nombre = $"Reporte_SmartProcessAI_{vm.Desde:yyyyMMdd}_{vm.Hasta:yyyyMMdd}.xlsx";
                return File(CrearExcel(vm),
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", nombre);
            }

            return View("Imprimir", vm);
        }

        private async Task<ReporteViewModel> ArmarReporte(DateTime? desde, DateTime? hasta, int? areaId,
            bool resumen, bool aprobadas, bool rechazados, bool historial, bool enviado)
        {
            // por defecto: desde el primer día de hace 2 meses hasta hoy
            var hoy = DateTime.Today;
            var inicio = (desde ?? new DateTime(hoy.Year, hoy.Month, 1).AddMonths(-2)).Date;
            var fin = (hasta ?? hoy).Date;
            if (fin < inicio)
                (inicio, fin) = (fin, inicio);
            var finExclusivo = fin.AddDays(1);

            var vm = new ReporteViewModel
            {
                Desde = inicio,
                Hasta = fin,
                AreaId = areaId > 0 ? areaId : null,
                Areas = await _db.Areas.OrderBy(a => a.Nombre).ToListAsync(),
                GeneradoPor = User.Identity?.Name ?? string.Empty,
                GeneradoEl = DateTime.Now
            };
            vm.AreaNombre = vm.Areas.FirstOrDefault(a => a.Id == vm.AreaId)?.Nombre ?? "Todas las áreas";

            // la primera vez que se abre la pantalla se usan las casillas del mockup
            if (enviado)
            {
                vm.IncluirResumen = resumen;
                vm.IncluirAprobadas = aprobadas;
                vm.IncluirRechazados = rechazados;
                vm.IncluirHistorial = historial;
            }

            var auditorias = _db.Auditorias.Where(a => a.Fecha >= inicio && a.Fecha < finExclusivo);
            if (vm.AreaId != null)
                auditorias = auditorias.Where(a => a.Proceso != null && a.Proceso.AreaId == vm.AreaId);
            vm.Auditorias = await auditorias.CountAsync();

            var consulta = _db.Hallazgos
                .Include(h => h.Tarea).ThenInclude(t => t!.Proceso)
                .Include(h => h.Area)
                .Include(h => h.Auditoria).ThenInclude(a => a!.Empresa)
                .Include(h => h.Auditoria).ThenInclude(a => a!.Proceso)
                .Include(h => h.Recomendaciones)
                .Include(h => h.Decisiones).ThenInclude(d => d.Usuario).ThenInclude(u => u!.Rol)
                .Where(h => h.Fecha >= inicio && h.Fecha < finExclusivo);
            if (vm.AreaId != null)
                consulta = consulta.Where(h => h.AreaId == vm.AreaId);
            var hallazgos = await consulta.OrderByDescending(h => h.Fecha).ToListAsync();

            vm.Hallazgos = hallazgos.Count;
            vm.Aprobados = hallazgos.Count(h => h.Estado == EstadosHallazgo.Aprobado);
            vm.Rechazados = hallazgos.Count(h => EsRechazado(h.Estado));
            vm.EnRevision = hallazgos.Count(h => h.Estado == EstadosHallazgo.Pendiente || h.Estado == EstadosHallazgo.EnRevisionGerente);

            vm.Bajo = hallazgos.Count(h => Formato.ClaseRiesgo(h.Riesgo) == "bajo");
            vm.Medio = hallazgos.Count(h => Formato.ClaseRiesgo(h.Riesgo) == "medio");
            vm.Alto = hallazgos.Count(h => Formato.ClaseRiesgo(h.Riesgo) == "alto");
            vm.Critico = hallazgos.Count(h => Formato.ClaseRiesgo(h.Riesgo) == "critico");

            vm.ListaHallazgos = hallazgos;
            vm.ListaAprobados = hallazgos.Where(h => h.Estado == EstadosHallazgo.Aprobado).ToList();
            vm.ListaRechazados = hallazgos.Where(h => EsRechazado(h.Estado)).ToList();
            // decisiones de Jefe y Gerente sobre los hallazgos del periodo
            vm.ListaHistorial = hallazgos.SelectMany(h => h.Decisiones).OrderByDescending(d => d.Fecha).ToList();
            vm.MinutosAhorrados = vm.ListaAprobados.Sum(h => h.Recomendaciones.FirstOrDefault()?.TiempoAhorradoMin ?? 0);

            return vm;
        }

        // motivo del rechazo: el comentario de la última decisión de rechazo
        public static string Motivo(Hallazgo h) =>
            h.Decisiones.Where(d => d.Accion == AccionesDecision.Rechazar)
                        .OrderByDescending(d => d.Fecha).FirstOrDefault()?.Comentario ?? string.Empty;

        // quién dio la aprobación final
        public static string AprobadoPor(Hallazgo h) =>
            h.Decisiones.Where(d => d.Accion == AccionesDecision.Aprobar && d.Nivel == NivelesDecision.Gerente)
                        .OrderByDescending(d => d.Fecha).FirstOrDefault()?.Usuario?.Nombre ?? string.Empty;

        public static string Verbo(string accion) => accion switch
        {
            AccionesDecision.Aprobar => "Aprobó",
            AccionesDecision.Rechazar => "Rechazó",
            AccionesDecision.Reactivar => "Reactivó",
            _ => accion
        };

        // ---------- Excel (.xlsx) sin librerías externas ----------

        private static byte[] CrearExcel(ReporteViewModel vm)
        {
            var hojas = new List<(string Nombre, List<string[]> Filas)>();

            hojas.Add(("Resumen", new List<string[]>
            {
                new[] { "Reporte de auditoría - SmartProcess AI" },
                new[] { "Periodo", $"{vm.Desde:dd/MM/yyyy} al {vm.Hasta:dd/MM/yyyy}" },
                new[] { "Área", vm.AreaNombre },
                new[] { "Generado por", vm.GeneradoPor },
                new[] { "Generado el", vm.GeneradoEl.ToString("dd/MM/yyyy HH:mm") },
                Array.Empty<string>(),
                new[] { "Métrica", "Valor" },
                new[] { "Auditorías", vm.Auditorias.ToString() },
                new[] { "Hallazgos", vm.Hallazgos.ToString() },
                new[] { "Aprobados", vm.Aprobados.ToString() },
                new[] { "Rechazados", vm.Rechazados.ToString() },
                new[] { "En revisión", vm.EnRevision.ToString() },
                new[] { "Minutos ahorrados al mes (aprobados)", vm.MinutosAhorrados.ToString() },
                Array.Empty<string>(),
                new[] { "Nivel de riesgo", "Hallazgos" },
                new[] { "Bajo", vm.Bajo.ToString() },
                new[] { "Medio", vm.Medio.ToString() },
                new[] { "Alto", vm.Alto.ToString() },
                new[] { "Crítico", vm.Critico.ToString() },
            }));

            if (vm.IncluirResumen)
            {
                var filas = new List<string[]> { new[] { "Fecha", "Hallazgo", "Proceso", "Área", "Riesgo", "Estado" } };
                filas.AddRange(vm.ListaHallazgos.Select(h => new[]
                {
                    h.Fecha.ToString("dd/MM/yyyy"), h.Descripcion, h.NombreProceso ?? "",
                    h.Area?.Nombre ?? "", Formato.TextoRiesgo(h.Riesgo), h.Estado
                }));
                hojas.Add(("Hallazgos", filas));
            }

            if (vm.IncluirAprobadas)
            {
                var filas = new List<string[]> { new[] { "Fecha", "Hallazgo", "Recomendación", "Prioridad", "Min. ahorrados al mes", "Aprobado por (Gerente)" } };
                filas.AddRange(vm.ListaAprobados.Select(h => new[]
                {
                    h.Fecha.ToString("dd/MM/yyyy"), h.Descripcion, h.Recomendaciones.FirstOrDefault()?.Descripcion ?? "",
                    Formato.TextoRiesgo(h.Riesgo), (h.Recomendaciones.FirstOrDefault()?.TiempoAhorradoMin ?? 0).ToString(), AprobadoPor(h)
                }));
                hojas.Add(("Recomendaciones aprobadas", filas));
            }

            if (vm.IncluirRechazados)
            {
                var filas = new List<string[]> { new[] { "Fecha", "Hallazgo", "Proceso", "Riesgo", "Estado", "Motivo" } };
                filas.AddRange(vm.ListaRechazados.Select(h => new[]
                {
                    h.Fecha.ToString("dd/MM/yyyy"), h.Descripcion, h.NombreProceso ?? "",
                    Formato.TextoRiesgo(h.Riesgo), h.Estado, Motivo(h)
                }));
                hojas.Add(("Hallazgos rechazados", filas));
            }

            if (vm.IncluirHistorial)
            {
                var filas = new List<string[]> { new[] { "Fecha", "Hallazgo", "Nivel", "Decisión", "Usuario", "Comentario" } };
                filas.AddRange(vm.ListaHistorial.Select(d => new[]
                {
                    d.Fecha.ToString("dd/MM/yyyy HH:mm"), d.Hallazgo?.Descripcion ?? "", d.Nivel,
                    Verbo(d.Accion), d.Usuario?.Nombre ?? "", d.Comentario
                }));
                hojas.Add(("Historial de decisiones", filas));
            }

            using var memoria = new MemoryStream();
            using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
            {
                void Agregar(string ruta, string xml)
                {
                    using var w = new StreamWriter(zip.CreateEntry(ruta).Open(), new UTF8Encoding(false));
                    w.Write(xml);
                }

                var tipos = new StringBuilder();
                var rels = new StringBuilder();
                var listaHojas = new StringBuilder();
                for (int i = 1; i <= hojas.Count; i++)
                {
                    tipos.Append($"<Override PartName=\"/xl/worksheets/sheet{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
                    rels.Append($"<Relationship Id=\"rId{i}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{i}.xml\"/>");
                    listaHojas.Append($"<sheet name=\"{Xml(hojas[i - 1].Nombre)}\" sheetId=\"{i}\" r:id=\"rId{i}\"/>");
                }
                rels.Append($"<Relationship Id=\"rId{hojas.Count + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");

                Agregar("[Content_Types].xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                    "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                    "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                    "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
                    "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>" +
                    tipos + "</Types>");
                Agregar("_rels/.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                    "</Relationships>");
                Agregar("xl/workbook.xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
                    "<sheets>" + listaHojas + "</sheets></workbook>");
                Agregar("xl/_rels/workbook.xml.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" + rels + "</Relationships>");
                // estilos: 1 = encabezado, 2 = celda de tabla (ajusta texto), 3 = título
                Agregar("xl/styles.xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                    "<fonts count=\"3\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"14\"/><name val=\"Calibri\"/></font></fonts>" +
                    "<fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>" +
                    "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFDDEFE4\"/><bgColor indexed=\"64\"/></patternFill></fill></fills>" +
                    "<borders count=\"2\"><border><left/><right/><top/><bottom/><diagonal/></border>" +
                    "<border><left style=\"thin\"><color rgb=\"FFBFBFBF\"/></left><right style=\"thin\"><color rgb=\"FFBFBFBF\"/></right><top style=\"thin\"><color rgb=\"FFBFBFBF\"/></top><bottom style=\"thin\"><color rgb=\"FFBFBFBF\"/></bottom><diagonal/></border></borders>" +
                    "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
                    "<cellXfs count=\"4\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
                    "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\" wrapText=\"1\"/></xf>" +
                    "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"top\" wrapText=\"1\"/></xf>" +
                    "<xf numFmtId=\"0\" fontId=\"2\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/></cellXfs>" +
                    "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
                    "</styleSheet>");

                for (int i = 0; i < hojas.Count; i++)
                    Agregar($"xl/worksheets/sheet{i + 1}.xml", Hoja(hojas[i].Filas, i == 0));
            }
            return memoria.ToArray();
        }

        private static string Hoja(List<string[]> filas, bool esResumen)
        {
            int columnas = Math.Max(1, filas.Max(f => f.Length));
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
            // en las hojas de detalle el encabezado queda fijo al desplazarse
            if (!esResumen)
                sb.Append("<sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>");
            sb.Append("<cols>");
            for (int c = 1; c <= columnas; c++)
            {
                // el título del resumen no cuenta para el ancho; el texto largo se ajusta en varias líneas
                int largo = filas.Where((f, i) => !(esResumen && i == 0))
                    .Max(f => f.Length >= c ? (f[c - 1] ?? "").Length : 0);
                int ancho = Math.Min(60, Math.Max(16, largo + 4));
                sb.Append($"<col min=\"{c}\" max=\"{c}\" width=\"{ancho}\" customWidth=\"1\"/>");
            }
            sb.Append("</cols><sheetData>");
            bool enTabla = false;
            for (int r = 0; r < filas.Count; r++)
            {
                bool encabezado = esResumen ? (filas[r].FirstOrDefault() is "Métrica" or "Nivel de riesgo") : r == 0;
                if (esResumen && filas[r].Length == 0)
                    enTabla = false;
                if (esResumen && encabezado)
                    enTabla = true;
                // 3 = título, 1 = encabezado, 2 = celda de tabla, 0 = texto suelto
                int estilo = esResumen && r == 0 ? 3 : encabezado ? 1 : (!esResumen || enTabla) ? 2 : 0;

                sb.Append($"<row r=\"{r + 1}\">");
                for (int c = 0; c < filas[r].Length; c++)
                {
                    string referencia = $"{(char)('A' + c)}{r + 1}";
                    string valor = filas[r][c] ?? "";
                    string atributo = estilo == 0 ? "" : $" s=\"{estilo}\"";
                    if (int.TryParse(valor, out int numero) && !encabezado)
                        sb.Append($"<c r=\"{referencia}\"{atributo}><v>{numero}</v></c>");
                    else
                        sb.Append($"<c r=\"{referencia}\" t=\"inlineStr\"{atributo}><is><t xml:space=\"preserve\">{Xml(valor)}</t></is></c>");
                }
                sb.Append("</row>");
            }
            sb.Append("</sheetData></worksheet>");
            return sb.ToString();
        }

        private static string Xml(string texto) => SecurityElement.Escape(texto) ?? string.Empty;
    }
}
