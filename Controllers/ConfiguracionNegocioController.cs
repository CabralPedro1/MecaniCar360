using System.Security.Claims;
using MecaniCar360.Attributes;
using MecaniCar360.Models;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MecaniCar360.Controllers
{
    [Authorize]
    public class ConfiguracionNegocioController : Controller
    {
        private const long LogoMaximoBytes = 512 * 1024;
        private readonly ConfiguracionNegocioService _service;

        public ConfiguracionNegocioController(ConfiguracionNegocioService service) => _service = service;

        [Permiso("NEGOCIO_CONFIGURAR")]
        public async Task<IActionResult> Index()
        {
            var resultado = await _service.ObtenerParaEdicionAsync(SolicitanteId());
            if (!resultado.Exitoso)
            {
                TempData["Error"] = resultado.Mensaje;
                return RedirectToAction("Index", "Inicio");
            }
            return View(resultado.Data);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("NEGOCIO_CONFIGURAR")]
        public async Task<IActionResult> Index(
            [Bind("Nombre,Cuit,Direccion,Telefono,Email")] ConfiguracionNegocio datos, IFormFile? logo)
        {
            if (!ModelState.IsValid) return View(datos);

            byte[]? contenido = null;
            string? tipo = null;
            if (logo is { Length: > 0 })
            {
                if (logo.Length > LogoMaximoBytes)
                {
                    ModelState.AddModelError("", "El logo no puede superar los 512 KB.");
                    return View(datos);
                }
                if (!logo.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                {
                    ModelState.AddModelError("", "El logo debe ser una imagen.");
                    return View(datos);
                }
                using var memoria = new MemoryStream();
                await logo.CopyToAsync(memoria);
                contenido = memoria.ToArray();
                tipo = logo.ContentType;
            }

            var resultado = await _service.GuardarAsync(datos, contenido, tipo, SolicitanteId());
            if (!resultado.Exitoso)
            {
                ModelState.AddModelError("", resultado.Mensaje);
                return View(datos);
            }
            TempData["Ok"] = resultado.Mensaje;
            return RedirectToAction(nameof(Index));
        }

        /// Sirve el logo para la pantalla de configuración.
        [Permiso("NEGOCIO_CONFIGURAR")]
        public async Task<IActionResult> Logo()
        {
            var datos = await _service.ObtenerAsync();
            if (datos.Logo is not { Length: > 0 }) return NotFound();
            return File(datos.Logo, datos.LogoTipoContenido ?? "image/png");
        }

        private int SolicitanteId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    }
}
