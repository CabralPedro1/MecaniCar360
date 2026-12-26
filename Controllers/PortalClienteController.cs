using System.Security.Claims;
using MecaniCar360.Attributes;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace MecaniCar360.Controllers;

// Adaptador MVC de las operaciones propias existentes. Los endpoints JSON se conservan.
[Authorize]
public sealed class PortalClienteController(
    VehiculoService vehiculos, TurnoService turnos, OrdenTrabajoService ordenes,
    PresupuestoService presupuestos, FacturaService facturas,
    PermisoService permisos, VehiculoPropioAltaService altaVehiculo, DatosClienteService datosCliente,
    RegistroCompletoClienteService registro, ClienteHabilitadoService habilitado) : Controller
{
    private int Actor => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    [HttpGet, Permiso("CLIENTE_VEHICULO_VER", "CLIENTE_TURNO_VER", "CLIENTE_ORDEN_VER", "CLIENTE_PRESUPUESTO_VER", "CLIENTE_FACTURA_VER", "GARANTIA_VER_PROPIA")]
    public async Task<IActionResult> MisDatos()
    {
        var u = await registro.ObtenerAsync(Actor);
        if (u == null || !await habilitado.EstaHabilitadoAsync(u.PersonaId)) return Forbid();
        return View(new ContactoClienteViewModel { Nombre = u.Persona.Nombre!, Apellido = u.Persona.Apellido!,
            Dni = u.Persona.Dni!, Email = u.EmailLogin, Telefono = u.Persona.Telefono! });
    }

    [HttpPost, ValidateAntiForgeryToken, Permiso("CLIENTE_VEHICULO_VER", "CLIENTE_TURNO_VER", "CLIENTE_ORDEN_VER", "CLIENTE_PRESUPUESTO_VER", "CLIENTE_FACTURA_VER", "GARANTIA_VER_PROPIA")]
    public async Task<IActionResult> MisDatos(ContactoClienteViewModel vm)
    {
        var u = await registro.ObtenerAsync(Actor);
        if (u == null || !await habilitado.EstaHabilitadoAsync(u.PersonaId)) return Forbid();
        if (ModelState.IsValid) {
            var r = await registro.ActualizarContactoAsync(Actor, vm);
            if (r.Exitoso) { TempData["Ok"] = r.Mensaje; return RedirectToAction(nameof(MisDatos)); }
            ModelState.AddModelError("", r.Mensaje);
        }
        vm.Nombre = u.Persona.Nombre!; vm.Apellido = u.Persona.Apellido!; vm.Dni = u.Persona.Dni!; vm.Email = u.EmailLogin;
        return View(vm);
    }

    [HttpGet, Permiso("CLIENTE_VEHICULO_VER", "CLIENTE_TURNO_VER", "CLIENTE_ORDEN_VER", "CLIENTE_PRESUPUESTO_VER", "CLIENTE_FACTURA_VER", "GARANTIA_VER_PROPIA")]
    public async Task<IActionResult> Index()
    {
        ViewBag.DatosPendientes = await datosCliente.PendientesRecepcionAsync(Actor);
        var inicio = new InicioOperativoViewModel { EsPortal = true };
        if (await permisos.TienePermisoAsync(Actor, "CLIENTE_ORDEN_VER"))
        {
            var propias = await ordenes.ObtenerPropiasAsync(Actor, limite: 4);
            if (propias.Exitoso)
            {
                inicio.Ordenes = propias.Data!;
                inicio.VerOrdenes = inicio.VerDetalle = true;
            }
        }
        if (await permisos.TienePermisoAsync(Actor, "CLIENTE_TURNO_CREAR"))
            inicio.Accesos.Add(new("Pedir turno", "PortalCliente", "NuevoTurno"));
        if (await permisos.TienePermisoAsync(Actor, "CLIENTE_TURNO_VER"))
        {
            inicio.Accesos.Add(new("Mis turnos", "PortalCliente", "MisTurnos"));
            var propios = await turnos.ObtenerTurnosPropiosAsync(Actor, proximosDesde: DateTime.Now);
            if (propios.Exitoso)
            {
                inicio.VerTurnos = true;
                inicio.Turnos = propios.Data!;
            }
        }
        if (await permisos.TienePermisoAsync(Actor, "CLIENTE_VEHICULO_VER"))
            inicio.Accesos.Add(new("Mis vehículos", "PortalCliente", "MisVehiculos"));
        if (await permisos.TienePermisoAsync(Actor, "CLIENTE_PRESUPUESTO_VER"))
            inicio.Accesos.Add(new("Mis presupuestos", "PortalCliente", "MisPresupuestos"));
        return View(inicio);
    }

    [HttpGet, Permiso("CLIENTE_VEHICULO_CREAR")]
    public async Task<IActionResult> NuevoVehiculo()
    {
        var r = await altaVehiculo.CatalogoAsync(Actor);
        if (!r.Exitoso) return Forbid();
        var marcas = await altaVehiculo.MarcasAsync(Actor);
        if (!marcas.Exitoso) return Forbid();
        ViewBag.Marcas = new SelectList(marcas.Data, "Id", "Nombre");
        ViewBag.Modelos = new SelectList(Array.Empty<CatalogoModelo>(), "Id", "Nombre");
        return View(new VehiculoPropioNuevoViewModel());
    }

    [HttpPost, ValidateAntiForgeryToken, Permiso("CLIENTE_VEHICULO_CREAR")]
    public async Task<IActionResult> NuevoVehiculo(VehiculoPropioNuevoViewModel model)
    {
        var catalogo = await altaVehiculo.CatalogoAsync(Actor);
        if (!catalogo.Exitoso) return Forbid();
        if (ModelState.IsValid)
        {
            var r = await altaVehiculo.CrearAsync(model, Actor);
            if (r.Exitoso) { TempData["Ok"] = r.Mensaje; return RedirectToAction(nameof(MisVehiculos)); }
            ModelState.AddModelError("", r.Mensaje);
        }
        var marcas = await altaVehiculo.MarcasAsync(Actor);
        if (!marcas.Exitoso) return Forbid();
        ViewBag.Marcas = new SelectList(marcas.Data, "Id", "Nombre", model.MarcaId);
        ViewBag.Modelos = new SelectList(catalogo.Data!.Where(m => m.MarcaId == model.MarcaId), "Id", "Nombre", model.ModeloId);
        return View(model);
    }

    [HttpGet, Permiso("CLIENTE_VEHICULO_CREAR")]
    public async Task<IActionResult> ModelosVehiculo(int marcaId)
    {
        var catalogo = await altaVehiculo.CatalogoAsync(Actor);
        if (!catalogo.Exitoso) return Forbid();
        return Json(catalogo.Data!.Where(m => m.MarcaId == marcaId).Select(m => new { id = m.Id, nombre = m.Nombre }));
    }

    [HttpGet, Permiso("CLIENTE_VEHICULO_VER")]
    public async Task<IActionResult> MisVehiculos()
    {
        var r = await vehiculos.ObtenerVehiculosPropiosAsync(Actor);
        return r.Exitoso ? View(r.Data) : Forbid();
    }

    [HttpGet, Permiso("CLIENTE_VEHICULO_VER")]
    public async Task<IActionResult> Vehiculo(int id)
    {
        var r = await vehiculos.ObtenerVehiculoPropioAsync(Actor, id);
        return r.Exitoso ? View(r.Data) : NotFound();
    }

    [HttpGet, Permiso("CLIENTE_TURNO_VER")]
    public async Task<IActionResult> MisTurnos()
    {
        var r = await turnos.ObtenerTurnosPropiosAsync(Actor);
        return r.Exitoso ? View(r.Data) : Forbid();
    }

    [HttpGet, Permiso("CLIENTE_TURNO_VER")]
    public async Task<IActionResult> Turno(int id)
    {
        var r = await turnos.ObtenerTurnoPropioAsync(Actor, id);
        ViewBag.FechaMaxima = await turnos.FechaMaximaReservaAsync();
        return r.Exitoso ? View(r.Data) : NotFound();
    }

    [HttpGet, Permiso("CLIENTE_TURNO_CREAR")]
    public async Task<IActionResult> NuevoTurno(int? vehiculoId = null)
    {
        var model = new NuevoTurnoPropioViewModel { VehiculoId = vehiculoId };
        return await CargarVehiculosAsync(model) ? View(model) : Forbid();
    }

    [HttpPost, ValidateAntiForgeryToken, Permiso("CLIENTE_TURNO_CREAR")]
    public async Task<IActionResult> NuevoTurno(NuevoTurnoPropioViewModel model)
    {
        if (!await CargarVehiculosAsync(model)) return Forbid();
        if (TurnoService.FaltaServicio(model.Tipo, model.ServicioId))
            ModelState.AddModelError(nameof(model.ServicioId), "Seleccione el servicio que necesita.");
        if (ModelState.IsValid)
        {
            var r = await turnos.CrearPropioAsync(Actor, model.VehiculoId, model.Tipo,
                model.FechaInicio, model.Motivo, model.Observaciones, model.ServicioId,
                model.ServicioId is { } elegido && model.VersionesVistas.TryGetValue(elegido, out var visto) ? visto : null);
            if (r.Exitoso)
            {
                TempData["Ok"] = r.Mensaje;
                return RedirectToAction(nameof(MisTurnos));
            }
            ModelState.AddModelError(string.Empty, r.Mensaje);
            // El catálogo pudo cambiar mientras se procesaba: el formulario debe mostrar lo que se va a aceptar.
            ViewBag.Servicios = await turnos.ObtenerServiciosOfrecidosAsync();
        }
        return View(model);
    }

    private async Task<bool> CargarVehiculosAsync(NuevoTurnoPropioViewModel model)
    {
        var r = await vehiculos.ObtenerVehiculosPropiosAsync(Actor);
        if (!r.Exitoso) return false;
        ViewBag.Servicios = await turnos.ObtenerServiciosOfrecidosAsync();
        ViewBag.Llegada = await turnos.ReglasLlegadaAsync();
        ViewBag.FechaMaxima = await turnos.FechaMaximaReservaAsync();
        ViewBag.Vehiculos = new SelectList(r.Data!.Select(v => new
        { v.Id, Nombre = $"{v.Patente} — {v.MarcaVisible} {v.ModeloVisible}" }), "Id", "Nombre", model.VehiculoId);
        return true;
    }

    [HttpPost, ValidateAntiForgeryToken, Permiso("CLIENTE_TURNO_CANCELAR")]
    public async Task<IActionResult> CancelarTurno(int id, string? motivo)
    {
        if (!ModelState.IsValid) return BadRequest();
        var r = await turnos.CancelarPropioAsync(id, Actor, motivo);
        TempData[r.Exitoso ? "Ok" : "Error"] = r.Mensaje;
        return RedirectToAction(nameof(Turno), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken, Permiso("CLIENTE_TURNO_CANCELAR"), Permiso("CLIENTE_TURNO_CREAR")]
    public async Task<IActionResult> ReprogramarTurno(int id, DateTime nuevaFechaInicio)
    {
        if (!ModelState.IsValid || nuevaFechaInicio == default)
            TempData["Error"] = "Seleccione una fecha y un horario válidos.";
        else
        {
            var r = await turnos.ReprogramarPropioAsync(id, nuevaFechaInicio, Actor);
            TempData[r.Exitoso ? "Ok" : "Error"] = r.Mensaje;
        }
        return RedirectToAction(nameof(Turno), new { id });
    }

    [HttpGet, Permiso("CLIENTE_ORDEN_VER")]
    public async Task<IActionResult> MisOrdenes()
    {
        var r = await ordenes.ObtenerPropiasAsync(Actor);
        return r.Exitoso ? View(r.Data) : Forbid();
    }

    [HttpGet, Permiso("CLIENTE_ORDEN_VER")]
    public async Task<IActionResult> Orden(int id)
    {
        var r = await ordenes.ObtenerPropiaAsync(id, Actor);
        if (!r.Exitoso) return NotFound();
        var presupuesto = await permisos.TienePermisoAsync(Actor, "CLIENTE_PRESUPUESTO_VER")
            ? (await presupuestos.ObtenerPropioAsync(id, Actor)).Data : null;
        var factura = await permisos.TienePermisoAsync(Actor, "CLIENTE_FACTURA_VER")
            ? (await facturas.ObtenerPorOrdenPropiaAsync(id, Actor)).Data : null;
        return View(new OrdenPropiaViewModel
        { Orden = r.Data!, Presupuesto = presupuesto, FacturaId = factura?.Id, Diagnostico = r.Data!.Diagnostico });
    }

    [HttpGet, Permiso("CLIENTE_PRESUPUESTO_VER")]
    public async Task<IActionResult> MisPresupuestos()
    {
        var r = await presupuestos.ListarPropiosAsync(Actor);
        return r.Exitoso ? View(r.Data) : Forbid();
    }
}
