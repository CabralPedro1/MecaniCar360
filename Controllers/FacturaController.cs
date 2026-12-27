using System.Security.Claims;
using MecaniCar360.Attributes;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MecaniCar360.Controllers
{
    [Authorize]
    public class FacturaController : Controller
    {
        private readonly FacturaService _facturaService;
        public FacturaController(FacturaService facturaService) => _facturaService = facturaService;

        [HttpGet("/Factura")]
        [HttpGet("/Factura/Index")]
        [Permiso("FACTURA_VER")]
        public async Task<IActionResult> Index(string? busqueda = null, int pagina = 1)
        {
            if (UsuarioId() is not int usuarioId) return Forbid();
            var resultado = await _facturaService.ListarAsync(usuarioId, busqueda, ModelState.IsValid ? pagina : 1);
            if (!resultado.Exitoso) return Forbid();
            ViewData["Pagina"] = resultado.Data;
            return View(resultado.Data!.Items);
        }

        [HttpGet]
        [Permiso("CLIENTE_FACTURA_VER")]
        public async Task<IActionResult> MisFacturas()
        {
            if (UsuarioId() is not int usuarioId) return Forbid();
            var resultado = await _facturaService.MisFacturasAsync(usuarioId);
            return resultado.Exitoso ? View(resultado.Data) : Forbid();
        }

        [HttpGet]
        [Permiso("FACTURA_VER")]
        public async Task<IActionResult> Detalle(int ordenTrabajoId)
        {
            if (UsuarioId() is not int usuarioId) return Forbid();
            return Mostrar(await _facturaService.ObtenerAsync(ordenTrabajoId, usuarioId), "Detalle");
        }

        [HttpGet]
        [Permiso("FACTURA_VER")]
        public async Task<IActionResult> PorId(int facturaId)
        {
            if (UsuarioId() is not int usuarioId) return Forbid();
            return Mostrar(await _facturaService.ObtenerPorIdAsync(facturaId, usuarioId), "Detalle");
        }

        [HttpGet]
        [Permiso("CLIENTE_FACTURA_VER")]
        public async Task<IActionResult> DetallePropio(int facturaId)
        {
            if (UsuarioId() is not int usuarioId) return Forbid();
            ViewData["Propia"] = true;
            return Mostrar(await _facturaService.ObtenerPropiaAsync(facturaId, usuarioId), "Detalle");
        }

        [HttpGet]
        [Permiso("PAGO_VER")]
        public async Task<IActionResult> Pagos(int facturaId)
        {
            if (UsuarioId() is not int usuarioId) return Forbid();
            return Mostrar(await _facturaService.ObtenerPagosAsync(facturaId, usuarioId), "Pagos");
        }

        [HttpGet]
        [Permiso("CLIENTE_FACTURA_VER")]
        public async Task<IActionResult> PagosPropios(int facturaId)
        {
            if (UsuarioId() is not int usuarioId) return Forbid();
            ViewData["Propia"] = true;
            return Mostrar(await _facturaService.ObtenerPropiaAsync(facturaId, usuarioId), "Pagos");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("FACTURA_CREAR")]
        public async Task<IActionResult> Emitir(int ordenTrabajoId,
            MecaniCar360.Models.Enums.TipoDescuento tipoDescuento = MecaniCar360.Models.Enums.TipoDescuento.SinDescuento,
            decimal descuentoValor = 0m)
        {
            if (UsuarioId() is not int usuarioId) return Forbid();
            if (!ModelState.IsValid) return BadRequest("Orden inválida.");
            var resultado = await _facturaService.EmitirAsync(ordenTrabajoId, usuarioId, tipoDescuento, descuentoValor);
            TempData[resultado.Exitoso ? "Ok" : "Error"] = resultado.Mensaje;
            return resultado.Exitoso && resultado.Data != null
                ? RedirectToAction(nameof(PorId), new { facturaId = resultado.Data.Id })
                : RedirectToAction("Detalle", "OrdenTrabajo", new { id = ordenTrabajoId });
        }

        [HttpGet]
        [Permiso("PAGO_REGISTRAR")]
        public async Task<IActionResult> RegistrarPago(int facturaId)
        {
            if (UsuarioId() is not int usuarioId) return Forbid();
            var resultado = await _facturaService.ObtenerParaPagoAsync(facturaId, usuarioId);
            if (!resultado.Exitoso || resultado.Data == null) return NotFound();
            var factura = resultado.Data;
            var saldo = factura.Total - factura.Pagos.Where(p => p.Estado == EstadoPago.Pagado).Sum(p => p.Monto);
            return View(new RegistrarPagoViewModel
            {
                FacturaId = factura.Id, Monto = saldo, SaldoEsperado = saldo, Factura = factura
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("PAGO_REGISTRAR")]
        public async Task<IActionResult> RegistrarPago(RegistrarPagoViewModel model)
        {
            if (UsuarioId() is not int usuarioId) return Forbid();
            if (ModelState.IsValid)
            {
                var resultado = await _facturaService.RegistrarPagoAsync(
                    model.FacturaId, model.Monto, model.MetodoPago, usuarioId, model.SaldoEsperado, model.PagaCon);
                if (resultado.Exitoso)
                {
                    TempData["Ok"] = resultado.Mensaje;
                    return RedirectToAction(nameof(RegistrarPago), new { facturaId = model.FacturaId });
                }
                ModelState.AddModelError(string.Empty, resultado.Mensaje);
            }
            var consulta = await _facturaService.ObtenerParaPagoAsync(model.FacturaId, usuarioId);
            if (!consulta.Exitoso || consulta.Data == null) return NotFound();
            model.Factura = consulta.Data;
            // Mantener el saldo observado al enviar: un POST repetido no se vuelve a cobrar.
            // El enlace Actualizar permite revisar el saldo antes de un nuevo intento.
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("FACTURA_ANULAR")]
        public async Task<IActionResult> Anular(int facturaId, string? motivo) =>
            await EjecutarYVolver(facturaId, actor => _facturaService.AnularFacturaAsync(facturaId, motivo, actor));

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("FACTURA_ANULAR")]
        public async Task<IActionResult> AnularPago(int facturaId, int pagoId, string? motivo) =>
            await EjecutarYVolver(facturaId, actor => _facturaService.AnularPagoAsync(facturaId, pagoId, motivo, actor));

        [HttpGet]
        [Permiso("FACTURA_VER")]
        public Task<IActionResult> Pdf(int facturaId, [FromServices] ComprobantesService comprobantes) => Descargar(facturaId, comprobantes, false);

        [HttpGet]
        [Permiso("CLIENTE_FACTURA_VER")]
        public Task<IActionResult> PdfPropio(int facturaId, [FromServices] ComprobantesService comprobantes) => Descargar(facturaId, comprobantes, true);

        private async Task<IActionResult> Descargar(int facturaId, ComprobantesService comprobantes, bool propia)
        {
            if (UsuarioId() is not int usuarioId) return Forbid();
            var r = await comprobantes.FacturaAsync(facturaId, usuarioId, propia);
            return r.Exitoso ? File(r.Data!.Contenido, "application/pdf", r.Data.Nombre) : NotFound();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("FACTURA_VER")]
        public async Task<IActionResult> EnviarPorCorreo(int facturaId, [FromServices] ComprobantesService comprobantes) =>
            await EjecutarYVolver(facturaId, actor => comprobantes.EnviarFacturaAsync(facturaId, actor));

        private async Task<IActionResult> EjecutarYVolver(int facturaId, Func<int, Task<ServiceResult>> operacion)
        {
            if (UsuarioId() is not int usuarioId) return Forbid();
            if (!ModelState.IsValid) return BadRequest("Datos inválidos.");
            var resultado = await operacion(usuarioId);
            TempData[resultado.Exitoso ? "Ok" : "Error"] = resultado.Mensaje;
            return RedirectToAction(nameof(PorId), new { facturaId });
        }

        private IActionResult Mostrar(ServiceResult<Factura> resultado, string vista) =>
            resultado.Exitoso && resultado.Data != null ? View(vista, resultado.Data) : NotFound();

        private int? UsuarioId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id > 0
            ? id : null;
    }
}
