using System.Security.Claims;
using MecaniCar360.Attributes;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace MecaniCar360.Controllers;

[Authorize, AdminEfectivo]
public sealed class ConfiguracionAgendaController(RecepcionAgendaService agenda) : Controller
{
    private int Actor => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    [HttpGet, Permiso("TURNO_VER")]
    public async Task<IActionResult> Index(DateTime? fecha)
    {
        if (!ModelState.IsValid || fecha?.Date == DateTime.MaxValue.Date) return BadRequest();
        var model = await agenda.ConsultarAsync(Actor, fecha ?? DateTime.Today);
        return model == null ? Forbid() : View(model);
    }
    [HttpPost, ValidateAntiForgeryToken, Permiso("TURNO_MODIFICAR")]
    public async Task<IActionResult> Guardar(ConfiguracionAgendaViewModel model)
    {
        if (!ModelState.IsValid) return View("Index", model);
        var r = await agenda.GuardarAsync(Actor, model.CupoDiario, model.ToleranciaMinutos, diasMaximos: model.DiasMaximosReserva, mesesSinVolver: model.MesesSinVolver);
        if (!r.Exitoso) { ModelState.AddModelError("", r.Mensaje); return View("Index", model); }
        TempData["Ok"] = r.Mensaje;
        return RedirectToAction(nameof(Index));
    }
    [HttpPost, ValidateAntiForgeryToken, Permiso("TURNO_MODIFICAR")]
    public async Task<IActionResult> Excepcion(DateTime? fecha, int? cupo, bool eliminar = false)
    {
        if (!ModelState.IsValid || !fecha.HasValue || fecha.Value == default || (!eliminar && !cupo.HasValue)) return BadRequest("Fecha y cupo requeridos.");
        var r = await agenda.GuardarAsync(Actor, cupo ?? 0, 30, fecha, eliminar);
        TempData[r.Exitoso ? "Ok" : "Error"] = r.Mensaje;
        return RedirectToAction(nameof(Index), new { fecha = fecha.Value.ToString("yyyy-MM-dd") });
    }
}
