using System.Security.Claims;
using MecaniCar360.Attributes;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MecaniCar360.Controllers;

[Authorize]
public sealed class AuditoriaController(AuditoriaService auditoria) : Controller
{
    [HttpGet, Permiso("AUDITORIA_VER")]
    public async Task<IActionResult> Index([FromQuery] AuditoriaFiltroViewModel filtro)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Forbid();
        // El servicio verifica autorización incluso cuando los filtros no son válidos.
        var r = await auditoria.ConsultarAsync(actor, filtro);
        if (!r.Exitoso && r.Mensaje == "Acceso denegado.") return Forbid();
        if (!ModelState.IsValid || !r.Exitoso)
        {
            if (ModelState.IsValid) ModelState.AddModelError("", r.Mensaje);
            return View(new AuditoriaPaginaViewModel { Filtro = filtro });
        }
        return View(r.Data);
    }

    [HttpGet, Permiso("AUDITORIA_VER")]
    public async Task<IActionResult> Detalle(int id)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Forbid();
        var r = await auditoria.DetalleAsync(actor, id);
        if (!r.Exitoso) return Forbid();
        return r.Data == null ? NotFound() : View(r.Data);
    }

    [HttpGet, Permiso("AUDITORIA_VER")]
    public async Task<IActionResult> Sesiones([FromQuery] SesionAuditoriaFiltro filtro)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Forbid();
        var r = await auditoria.SesionesAsync(actor, filtro);
        if (!r.Exitoso && r.Mensaje == "Acceso denegado.") return Forbid();
        if (!ModelState.IsValid || !r.Exitoso)
        {
            if (ModelState.IsValid) ModelState.AddModelError("", r.Mensaje);
            return View(new SesionesAuditoriaPagina { Filtro = filtro });
        }
        return View(r.Data);
    }
    [HttpGet, Permiso("AUDITORIA_VER")]
    public async Task<IActionResult> Sesion(Guid id, int pagina = 1)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Forbid();
        var r = await auditoria.SesionAsync(actor, id, pagina);
        if (!r.Exitoso) return Forbid();
        return r.Data == null ? NotFound() : View(r.Data);
    }
}
