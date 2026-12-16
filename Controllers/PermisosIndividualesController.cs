using System.Security.Claims;
using MecaniCar360.Attributes;
using MecaniCar360.Models;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MecaniCar360.Controllers
{
    /// <summary>
    /// Administración de permisos individuales. Autoridad: ADMIN efectivo + patente reservada
    /// USUARIO_PERMISOS_ADMINISTRAR; el servicio vuelve a validar ambas dentro de la transacción.
    /// </summary>
    [Authorize, AdminEfectivo, Permiso(PoliticaPermisosIndividuales.PatenteAdministracion)]
    public class PermisosIndividualesController : Controller
    {
        private readonly PermisosIndividualesService _service;
        public PermisosIndividualesController(PermisosIndividualesService service) => _service = service;

        private int ActorId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

        [HttpGet]
        public async Task<IActionResult> Index(int id, string? modulo, string? estado)
        {
            var r = await _service.ObtenerAsync(ActorId(), id);
            if (!r.Exitoso) return r.Mensaje == "Acceso denegado." ? Forbid() : NotFound();
            return View(Construir(r.Data!, modulo, estado));
        }

        internal static PermisosIndividualesViewModel Construir(EstadoPermisosPersona estado, string? modulo, string? filtroEstado)
        {
            var d = estado.Detalle;
            var cuentaPropia = false;
            var heredadas = new HashSet<string>(d.Heredadas.Keys, StringComparer.OrdinalIgnoreCase);
            var excepciones = d.Excepciones.ToDictionary(e => e.Patente, StringComparer.OrdinalIgnoreCase);
            var filas = new List<FilaPermisoIndividual>();
            var elegibleTarget = !d.CombinacionIncompatible && !d.EsAdmin && !d.SoloCliente && d.PersonaActiva && d.RolesOperativos.Count > 0;
            foreach (var p in PoliticaPermisosIndividuales.Clasificadas.OrderBy(x => x, StringComparer.Ordinal))
            {
                var clase = PoliticaPermisosIndividuales.Clase(p)!;
                excepciones.TryGetValue(p, out var ex);
                var actual = ex == null ? "Heredar" : ex.Efecto == EfectoPatente.Permitir ? "Permitir" : "Denegar";
                var hereda = heredadas.Contains(p);
                var estadoTxt = ex?.Efecto == EfectoPatente.Denegar ? "Denegada"
                    : ex?.Efecto == EfectoPatente.Permitir ? (d.Efectivas.Contains(p) ? "Concedida" : "Concedida sin efecto actual")
                    : hereda ? "Heredada" : "No disponible";
                var puedePermitir = elegibleTarget && actual != "Permitir" &&
                    PoliticaPermisosIndividuales.MotivoNoConcedible(p, d.RolesOperativos, heredadas) == null;
                var puedeDenegar = elegibleTarget && actual != "Denegar" &&
                    PoliticaPermisosIndividuales.MotivoNoDenegable(p, heredadas) == null;
                string? motivoNo = null;
                if (!puedePermitir && !puedeDenegar && actual == "Heredar")
                    motivoNo = !hereda
                        ? PoliticaPermisosIndividuales.MotivoNoConcedible(p, d.RolesOperativos, heredadas)
                        : PoliticaPermisosIndividuales.MotivoNoDenegable(p, heredadas);
                var origen = d.Heredadas.TryGetValue(p, out var o) ? $"{string.Join(", ", o.Roles)} · {string.Join(", ", o.Familias)}" : "—";
                filas.Add(new FilaPermisoIndividual(p, PoliticaPermisosIndividuales.Modulo(p), estadoTxt, origen,
                    d.Efectivas.Contains(p), actual, puedePermitir, puedeDenegar, motivoNo, ex?.Motivo, clase.Requiere));
            }
            _ = cuentaPropia;
            var modulos = filas.Select(f => f.Modulo).Distinct().OrderBy(m => m, StringComparer.Ordinal).ToList();
            IEnumerable<FilaPermisoIndividual> sel = filas;
            if (!string.IsNullOrWhiteSpace(modulo)) sel = sel.Where(f => f.Modulo == modulo);
            if (!string.IsNullOrWhiteSpace(filtroEstado)) sel = sel.Where(f => f.Estado == filtroEstado);
            return new PermisosIndividualesViewModel
            {
                PersonaId = d.PersonaId, Huella = estado.Huella, CuentaActiva = d.CuentaActiva,
                Roles = d.Roles.Select(r => r.Nombre + (r.Operativo ? "" : " (no operativo)")).ToList(),
                Filas = sel.ToList(), Modulos = modulos, FiltroModulo = modulo, FiltroEstado = filtroEstado,
                TotalEfectivas = d.Efectivas.Count, TotalExcepciones = d.Excepciones.Count,
                NoAdmiteExcepciones = d.CombinacionIncompatible ? "La persona posee una combinación de roles incompatible (CLIENTE con roles internos): no se le otorgan permisos y debe regularizarse antes de administrar excepciones."
                    : d.EsAdmin ? "Un administrador no admite excepciones individuales: posee todos los permisos."
                    : d.SoloCliente ? "Un cliente no admite permisos individuales."
                    : !d.PersonaActiva ? "La persona está desactivada: no admite permisos individuales."
                    : d.RolesOperativos.Count == 0 ? "La persona no posee ningún rol interno operativo vigente."
                    : null
            };
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Previsualizar(int id, string huella, List<CambioPermisoForm> cambios)
        {
            var estado = await _service.ObtenerAsync(ActorId(), id);
            if (!estado.Exitoso) return estado.Mensaje == "Acceso denegado." ? Forbid() : NotFound();
            var d = estado.Data!.Detalle;
            // Sólo viajan los cambios reales respecto de la configuración vigente.
            var reales = (cambios ?? new()).Where(c => Enum.TryParse<AccionPermiso>(c.Accion, out _) &&
                c.Accion != ActualDe(d, c.Patente)).Take(PoliticaPermisosIndividuales.MaximoCambiosPorLote + 1).ToList();
            if (reales.Count == 0) { TempData["Error"] = "No seleccionó ningún cambio."; return RedirectToAction(nameof(Index), new { id }); }
            var vista = await _service.PrevisualizarAsync(ActorId(), id,
                reales.Select(c => new CambioPermiso(c.Patente, Enum.Parse<AccionPermiso>(c.Accion))).ToList());
            if (!vista.Exitoso) { TempData["Error"] = vista.Mensaje; return RedirectToAction(nameof(Index), new { id }); }
            return View("Confirmar", new ConfirmarPermisosViewModel { PersonaId = id, Huella = huella, Cambios = reales, Vista = vista.Data });
        }

        private static string ActualDe(PermisoService.DetallePermisosPersona d, string patente)
        {
            var e = d.Excepciones.FirstOrDefault(x => x.Patente.Equals(patente, StringComparison.OrdinalIgnoreCase));
            return e == null ? "Heredar" : e.Efecto == EfectoPatente.Permitir ? "Permitir" : "Denegar";
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Aplicar(int id, string huella, string? motivo, List<CambioPermisoForm> cambios)
        {
            var lista = (cambios ?? new()).Where(c => Enum.TryParse<AccionPermiso>(c.Accion, out _))
                .Select(c => new CambioPermiso(c.Patente, Enum.Parse<AccionPermiso>(c.Accion))).ToList();
            var r = await _service.AplicarAsync(ActorId(), id, lista, motivo, huella);
            if (r.Mensaje == "Acceso denegado.") return Forbid();
            TempData[r.Exitoso ? "Ok" : "Error"] = r.Mensaje;
            return RedirectToAction(nameof(Index), new { id });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Restablecer(int id, string huella, string? motivo)
        {
            var r = await _service.RestablecerTodoAsync(ActorId(), id, motivo, huella);
            if (r.Mensaje == "Acceso denegado.") return Forbid();
            TempData[r.Exitoso ? "Ok" : "Error"] = r.Mensaje;
            return RedirectToAction(nameof(Index), new { id });
        }
    }
}
