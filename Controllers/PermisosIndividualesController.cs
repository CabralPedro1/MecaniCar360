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
        public async Task<IActionResult> Index(int id)
        {
            var r = await _service.ObtenerAsync(ActorId(), id);
            if (!r.Exitoso) return r.Mensaje == "Acceso denegado." ? Forbid() : NotFound();
            return View(Construir(r.Data!));
        }

        [NonAction]
        public static PermisosIndividualesViewModel Construir(EstadoPermisosPersona estado)
        {
            var d = estado.Detalle;
            var heredadas = new HashSet<string>(d.Heredadas.Keys, StringComparer.OrdinalIgnoreCase);
            var excepciones = d.Excepciones.ToDictionary(e => e.Patente, StringComparer.OrdinalIgnoreCase);
            var filas = new List<FilaPermisoIndividual>();
            var elegibleTarget = !d.CombinacionIncompatible && !d.EsAdmin && !d.SoloCliente && d.PersonaActiva && d.RolesOperativos.Count > 0;
            // Las personas que no admiten excepciones no tienen nada que configurar.
            foreach (var p in elegibleTarget ? PoliticaPermisosIndividuales.Clasificadas : Enumerable.Empty<string>())
            {
                var clase = PoliticaPermisosIndividuales.Clase(p)!;
                excepciones.TryGetValue(p, out var ex);
                var actual = ex == null ? "Heredar" : ex.Efecto == EfectoPatente.Permitir ? "Permitir" : "Denegar";
                var hereda = heredadas.Contains(p);
                var puedePermitir = actual != "Permitir" &&
                    PoliticaPermisosIndividuales.MotivoNoConcedible(p, d.RolesOperativos, heredadas) == null;
                var puedeDenegar = actual != "Denegar" &&
                    PoliticaPermisosIndividuales.MotivoNoDenegable(p, heredadas) == null;
                // Sin nada que cambiar no se muestra. El servidor sigue rechazando cualquier cambio no admitido.
                if (!puedePermitir && !puedeDenegar && actual == "Heredar") continue;
                var roles = d.Heredadas.TryGetValue(p, out var o) ? string.Join(", ", o.Roles.Select(MecaniCar360.Helpers.NombresPermisos.NombreRol)) : "";
                filas.Add(new FilaPermisoIndividual(p, PoliticaPermisosIndividuales.Modulo(p), hereda, roles, actual, puedePermitir, puedeDenegar,
                    actual == "Permitir" && !hereda && PoliticaPermisosIndividuales.MotivoNoConcedible(p, d.RolesOperativos, heredadas) != null, ex?.Motivo, clase.Requiere));
            }
            return new PermisosIndividualesViewModel
            {
                PersonaId = d.PersonaId, Nombre = estado.Nombre, Huella = estado.Huella, CuentaActiva = d.CuentaActiva,
                Roles = d.Roles.Select(r => MecaniCar360.Helpers.NombresPermisos.NombreRol(r.Nombre) + (r.Operativo ? "" : " (no operativo)")).ToList(),
                Filas = filas.OrderBy(f => MecaniCar360.Helpers.NombresPermisos.NombreModulo(f.Modulo), StringComparer.CurrentCulture)
                    .ThenBy(f => MecaniCar360.Helpers.NombresPermisos.Nombre(f.Patente), StringComparer.CurrentCulture).ToList(),
                TotalExcepciones = d.Excepciones.Count,
                NoAdmiteExcepciones = d.CombinacionIncompatible ? "La persona posee una combinación de roles incompatible (CLIENTE con roles internos): no se le otorgan permisos y debe regularizarse antes de administrar excepciones."
                    : d.EsAdmin ? "Un administrador no admite excepciones individuales."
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
            return View("Confirmar", new ConfirmarPermisosViewModel { PersonaId = id, Nombre = estado.Data!.Nombre, Huella = huella, Cambios = reales, Vista = vista.Data, CuentaInactiva = !d.CuentaActiva });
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
