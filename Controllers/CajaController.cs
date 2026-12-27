using System.Security.Claims;
using MecaniCar360.Attributes;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace MecaniCar360.Controllers;

[Authorize]
public sealed class CajaController(CajaService caja) : Controller
{
    private int Actor => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    [HttpGet, Permiso("PAGO_VER")]
    public async Task<IActionResult> Index(int pagina = 1)
    {
        var r = await caja.ConsultarAsync(Actor, ModelState.IsValid ? pagina : 1);
        return r.Exitoso ? View(r.Data) : Forbid();
    }

    [HttpPost, ValidateAntiForgeryToken, Permiso("PAGO_REGISTRAR")]
    public async Task<IActionResult> Cerrar(decimal fondoInicial, decimal contado, decimal totalVisto, string? observaciones)
    {
        if (!ModelState.IsValid) TempData["Error"] = "Ingrese importes válidos.";
        else
        {
            var r = await caja.CerrarAsync(Actor, fondoInicial, contado, totalVisto, observaciones);
            TempData[r.Exitoso ? "Ok" : "Error"] = r.Mensaje;
        }
        return RedirectToAction(nameof(Index));
    }
}
