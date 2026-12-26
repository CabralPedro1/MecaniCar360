using System.Security.Claims;
using MecaniCar360.Attributes;
using MecaniCar360.Models;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MecaniCar360.Controllers;

[Authorize]
public sealed class ServicioController(CatalogoServiciosService catalogo) : Controller
{
    private int Actor => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    [HttpGet, Permiso("NEGOCIO_CONFIGURAR")]
    public async Task<IActionResult> Index()
    {
        var r = await catalogo.ObtenerTodosAsync(Actor);
        return r.Exitoso ? View(r.Data) : Forbid();
    }

    [HttpGet, Permiso("NEGOCIO_CONFIGURAR")]
    public IActionResult Crear() => View("Formulario", new ServicioEdicionViewModel());

    [HttpPost, ValidateAntiForgeryToken, Permiso("NEGOCIO_CONFIGURAR")]
    public async Task<IActionResult> Crear([Bind("Nombre,Descripcion,Precio")] ServicioEdicionViewModel model) =>
        await GuardarAsync(model, m => catalogo.CrearAsync(m, Actor));

    [HttpGet, Permiso("NEGOCIO_CONFIGURAR")]
    public async Task<IActionResult> Editar(int id)
    {
        var r = await catalogo.ObtenerPorIdAsync(id, Actor);
        return r.Exitoso
            ? View("Formulario", new ServicioEdicionViewModel
            { Id = r.Data!.Id, Nombre = r.Data.Nombre, Descripcion = r.Data.Descripcion, Precio = r.Data.Precio })
            : NotFound();
    }

    [HttpPost, ValidateAntiForgeryToken, Permiso("NEGOCIO_CONFIGURAR")]
    public async Task<IActionResult> Editar([Bind("Id,Nombre,Descripcion,Precio")] ServicioEdicionViewModel model) =>
        await GuardarAsync(model, m => catalogo.EditarAsync(m, Actor));

    [HttpPost, ValidateAntiForgeryToken, Permiso("NEGOCIO_CONFIGURAR")]
    public async Task<IActionResult> CambiarEstado(int id)
    {
        var r = await catalogo.CambiarEstadoAsync(id, Actor);
        TempData[r.Exitoso ? "Ok" : "Error"] = r.Mensaje;
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> GuardarAsync(ServicioEdicionViewModel model,
        Func<ServicioEdicionViewModel, Task<Models.DTOs.ServiceResult>> guardar)
    {
        if (!ModelState.IsValid) return View("Formulario", model);
        var r = await guardar(model);
        if (!r.Exitoso)
        {
            ModelState.AddModelError(string.Empty, r.Mensaje);
            return View("Formulario", model);
        }
        TempData["Ok"] = r.Mensaje;
        return RedirectToAction(nameof(Index));
    }
}
