using System.Security.Claims;
using MecaniCar360.Attributes;
using MecaniCar360.Models.Enums;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MecaniCar360.Controllers
{
    /// R07: órdenes de compra a proveedor.
    [Authorize]
    public class OrdenCompraController : Controller
    {
        private readonly OrdenCompraService _service;
        private readonly ConfiguracionNegocioService _negocio;

        public OrdenCompraController(OrdenCompraService service, ConfiguracionNegocioService negocio)
        {
            _service = service;
            _negocio = negocio;
        }

        [Permiso("COMPRA_VER")]
        public async Task<IActionResult> Index()
        {
            var resultado = await _service.ObtenerTodasAsync(SolicitanteId());
            if (!resultado.Exitoso)
            {
                TempData["Error"] = resultado.Mensaje;
                return View(new List<Models.OrdenCompra>());
            }
            return View(resultado.Data);
        }

        [Permiso("COMPRA_VER")]
        public async Task<IActionResult> Detalle(int id)
        {
            var resultado = await _service.ObtenerPorIdAsync(id, SolicitanteId());
            if (!resultado.Exitoso) return NotFound();

            ViewBag.Repuestos = await _service.RepuestosActivosAsync();
            return View(resultado.Data);
        }

        [Permiso("COMPRA_CREAR")]
        public async Task<IActionResult> Crear()
        {
            ViewBag.Proveedores = await _service.ProveedoresActivosAsync();
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("COMPRA_CREAR")]
        public async Task<IActionResult> Crear(int proveedorId, TipoDocumentoCompra tipoDocumento, string? observaciones)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = "Los datos de la compra no son válidos.";
                ViewBag.Proveedores = await _service.ProveedoresActivosAsync();
                return View();
            }
            var resultado = await _service.CrearAsync(proveedorId, tipoDocumento, observaciones, SolicitanteId());
            if (!resultado.Exitoso)
            {
                TempData["Error"] = resultado.Mensaje;
                ViewBag.Proveedores = await _service.ProveedoresActivosAsync();
                return View();
            }
            TempData["Ok"] = resultado.Mensaje;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("COMPRA_CREAR")]
        public async Task<IActionResult> AgregarItem(int id, int repuestoId, int cantidad, decimal precioCompra, decimal? precioVenta)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = "Los datos del ítem no son válidos. Revise cantidades e importes.";
                return RedirectToAction(nameof(Detalle), new { id });
            }
            var resultado = await _service.AgregarItemAsync(id, repuestoId, cantidad, precioCompra, precioVenta ?? 0m, SolicitanteId());
            TempData[resultado.Exitoso ? "Ok" : "Error"] = resultado.Mensaje;
            return RedirectToAction(nameof(Detalle), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("COMPRA_CREAR")]
        public async Task<IActionResult> QuitarItem(int id, int itemId)
        {
            var resultado = await _service.QuitarItemAsync(id, itemId, SolicitanteId());
            TempData[resultado.Exitoso ? "Ok" : "Error"] = resultado.Mensaje;
            return RedirectToAction(nameof(Detalle), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("COMPRA_CONFIRMAR")]
        public async Task<IActionResult> Confirmar(int id)
        {
            var resultado = await _service.ConfirmarAsync(id, SolicitanteId());
            TempData[resultado.Exitoso ? "Ok" : "Error"] = resultado.Mensaje;
            return RedirectToAction(nameof(Detalle), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("COMPRA_ANULAR")]
        public async Task<IActionResult> Anular(int id)
        {
            var resultado = await _service.AnularAsync(id, SolicitanteId());
            TempData[resultado.Exitoso ? "Ok" : "Error"] = resultado.Mensaje;
            return RedirectToAction(nameof(Detalle), new { id });
        }

        /// Comprobante de la orden en PDF, con la cabecera del negocio.
        [Permiso("COMPRA_VER")]
        public async Task<IActionResult> Comprobante(int id)
        {
            var resultado = await _service.ObtenerPorIdAsync(id, SolicitanteId());
            if (!resultado.Exitoso) return NotFound();

            var bytes = ReportePdf.OrdenCompra(resultado.Data!, await _negocio.ObtenerAsync());
            return File(bytes, "application/pdf", $"OrdenCompra_{resultado.Data!.Numero}.pdf");
        }

        private int SolicitanteId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    }
}
