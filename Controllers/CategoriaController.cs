using System.Security.Claims;
using MecaniCar360.Attributes;
using MecaniCar360.Models;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MecaniCar360.Controllers
{
    [Authorize]
    public class CategoriaController : Controller
    {
        private readonly CategoriaService _service;

        public CategoriaController(CategoriaService service) => _service = service;

        [Permiso("CATEGORIA_VER")]
        public async Task<IActionResult> Index()
        {
            var resultado = await _service.ObtenerTodasAsync(SolicitanteId());
            if (!resultado.Exitoso)
            {
                TempData["Error"] = resultado.Mensaje;
                return View(new List<Categoria>());
            }
            return View(resultado.Data);
        }

        [Permiso("CATEGORIA_VER")]
        public async Task<IActionResult> Detalle(int id)
        {
            var resultado = await _service.ObtenerPorIdAsync(id, SolicitanteId());
            return resultado.Exitoso ? View(resultado.Data) : NotFound();
        }

        [Permiso("CATEGORIA_CREAR")]
        public IActionResult Crear() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("CATEGORIA_CREAR")]
        public async Task<IActionResult> Crear([Bind("Nombre,Descripcion")] Categoria categoria)
        {
            if (!ModelState.IsValid) return View(categoria);

            var resultado = await _service.CrearAsync(categoria, SolicitanteId());
            if (!resultado.Exitoso)
            {
                ModelState.AddModelError("", resultado.Mensaje);
                return View(categoria);
            }
            TempData["Ok"] = resultado.Mensaje;
            return RedirectToAction(nameof(Index));
        }

        [Permiso("CATEGORIA_MODIFICAR")]
        public async Task<IActionResult> Editar(int id)
        {
            var resultado = await _service.ObtenerPorIdAsync(id, SolicitanteId());
            return resultado.Exitoso ? View(resultado.Data) : NotFound();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("CATEGORIA_MODIFICAR")]
        public async Task<IActionResult> Editar([Bind("Id,Nombre,Descripcion")] Categoria categoria)
        {
            if (!ModelState.IsValid) return View(categoria);

            var resultado = await _service.EditarAsync(categoria, SolicitanteId());
            if (!resultado.Exitoso)
            {
                ModelState.AddModelError("", resultado.Mensaje);
                return View(categoria);
            }
            TempData["Ok"] = resultado.Mensaje;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("CATEGORIA_DESACTIVAR")]
        public async Task<IActionResult> CambiarEstado(int id)
        {
            var resultado = await _service.CambiarEstadoAsync(id, SolicitanteId());
            TempData[resultado.Exitoso ? "Ok" : "Error"] = resultado.Mensaje;
            return RedirectToAction(nameof(Index));
        }

        private int SolicitanteId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    }
}
