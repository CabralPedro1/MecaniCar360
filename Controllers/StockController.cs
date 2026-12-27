using MecaniCar360.Data;
using MecaniCar360.Models.Enums;
using Microsoft.EntityFrameworkCore;
using MecaniCar360.Attributes;
using System.Security.Claims;
using MecaniCar360.Models;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace MecaniCar360.Controllers
{
    [Authorize]
    public class StockController : Controller
    {
        private readonly StockService _service;
        private readonly CategoriaService _categorias;
        private readonly MecaniCarContext _context;
        private readonly PermisoService _permisos;
        private readonly ProveedorService _proveedorService;

        public StockController(
            StockService service,
            ProveedorService proveedorService, MecaniCarContext context, PermisoService permisos, CategoriaService categorias)
        {
            _categorias = categorias;
            _service = service;
            _context = context;
            _permisos = permisos;
            _proveedorService = proveedorService;
        }

        // ======================================
        // LISTADO
        // ======================================

        [Permiso("STOCK_VER")]
        public async Task<IActionResult> Index()
        {
            if (!await _permisos.TienePermisoAsync(SolicitanteId(), "PROVEEDOR_VER"))
                return await ConsultaTecnica(null);
            var resultado = await _service.ObtenerRepuestosAsync(SolicitanteId());

            if (!resultado.Exitoso)
            {
                TempData["Error"] = resultado.Mensaje;
                return View(new List<Repuesto>());
            }

            return View(resultado.Data);
        }

        // ======================================
        // DETALLE
        // ======================================

        [Permiso("STOCK_VER")]
        public async Task<IActionResult> Detalle(int id)
        {
            if (!await _permisos.TienePermisoAsync(SolicitanteId(), "PROVEEDOR_VER"))
                return await ConsultaTecnica(id);
            var resultado = await _service.ObtenerRepuestoAsync(id, SolicitanteId());

            if (!resultado.Exitoso)
                return NotFound();

            var activo = resultado.Data!.Activo;
            var puedeIngreso = activo && await _permisos.TienePermisoAsync(SolicitanteId(), "STOCK_INGRESO_REGISTRAR");
            var puedeSalida = activo && await _permisos.TienePermisoAsync(SolicitanteId(), "STOCK_SALIDA_REGISTRAR");
            var puedeAjuste = activo && await _permisos.TienePermisoAsync(SolicitanteId(), "STOCK_AJUSTE_REGISTRAR");
            var puedeMover = puedeIngreso || puedeSalida || puedeAjuste;
            ViewData["PuedeMover"] = puedeMover;
            ViewData["PuedeIngreso"] = puedeIngreso;
            ViewData["PuedeSalida"] = puedeSalida;
            ViewData["PuedeAjuste"] = puedeAjuste;
            ViewData["PuedeAdministrarProveedores"] = await _permisos.TienePermisoAsync(SolicitanteId(), "STOCK_PROVEEDOR_MODIFICAR");
            ViewData["PuedeModificar"] = await _permisos.EsAdministradorAsync(SolicitanteId()) && await _permisos.TienePermisoAsync(SolicitanteId(), "STOCK_MODIFICAR");
            var ordenes = new List<SelectListItem>();
            var lotes = new List<SelectListItem>();
            if (puedeMover)
            {
                ordenes = await _context.OrdenesTrabajo.AsNoTracking()
                    .Where(o => (o.EstadoActual == EstadoOrden.Diagnostico || o.EstadoActual == EstadoOrden.EsperandoAprobacion ||
                            o.EstadoActual == EstadoOrden.Aprobado || o.EstadoActual == EstadoOrden.EnReparacion)
                        && !o.FechaFin.HasValue && o.Factura == null)
                    .OrderBy(o => o.Id)
                    .Select(o => new SelectListItem { Value = o.Id.ToString(), Text = "OT #" + o.Id + " - " + o.EstadoActual })
                    .ToListAsync();
                var disponibles = await _context.LotesRepuesto.AsNoTracking()
                    .Where(l => l.RepuestoId == id && l.CantidadDisponible < l.CantidadIngresada)
                    .OrderBy(l => l.FechaIngreso).ThenBy(l => l.Id)
                    .Select(l => new { l.Id, l.CodigoLote, l.FechaIngreso, l.CantidadIngresada, l.CantidadDisponible,
                        Proveedor = l.ProveedorRepuesto.Proveedor.Nombre }).ToListAsync();
                lotes = disponibles.Select(l => new SelectListItem {
                    Value = l.Id.ToString(),
                    Text = $"{l.CodigoLote} | {l.FechaIngreso.ToLocalTime():dd/MM/yyyy HH:mm} | Ingresadas: {l.CantidadIngresada} | Disponibles: {l.CantidadDisponible} | {l.Proveedor}"
                }).ToList();
            }
            PrepararClavesMovimiento();
            ViewData["OrdenesSalida"] = ordenes;
            ViewData["LotesRestitucion"] = lotes;
            return View(resultado.Data);
        }

        // ======================================
        // ADMINISTRAR PROVEEDORES
        // ======================================

        [Permiso("STOCK_PROVEEDOR_MODIFICAR")]
        public async Task<IActionResult> AdministrarProveedores(int id)
        {
            var resultadoRepuesto = await _service.ObtenerRepuestoAsync(id, SolicitanteId());

            if (!resultadoRepuesto.Exitoso)
                return NotFound();

            var resultadoProveedores = await _service.ObtenerProveedoresDeRepuestoAsync(id, SolicitanteId());

            if (!resultadoProveedores.Exitoso)
            {
                TempData["Error"] = resultadoProveedores.Mensaje;
                return RedirectToAction(nameof(Index));
            }

            var resultadoDisponibles = await _proveedorService.ObtenerTodosAsync(SolicitanteId());

            if (!resultadoDisponibles.Exitoso)
            {
                TempData["Error"] = resultadoDisponibles.Mensaje;
                return RedirectToAction(nameof(Index));
            }

            var repuesto = resultadoRepuesto.Data!;
            var proveedores = resultadoProveedores.Data!;
            var disponibles = resultadoDisponibles.Data!;

            var viewModel = new AdministrarProveedoresViewModel
            {
                RepuestoId = repuesto.Id,
                Repuesto = repuesto,
                Proveedores = proveedores,

                ProveedoresDisponibles = disponibles
                    .Where(p => p.Activo && !proveedores.Any(pr => pr.ProveedorId == p.Id && pr.Activo))
                    .Select(p => new SelectListItem
                    {
                        Value = p.Id.ToString(),
                        Text = $"{p.Nombre} {p.Apellido}"
                    })
                    .ToList()
            };

            return View(viewModel);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("STOCK_PROVEEDOR_MODIFICAR")]
        public async Task<IActionResult> AgregarProveedor(
            AdministrarProveedoresViewModel model)
        {
            if (!ModelState.IsValid) return await ProveedoresRechazados(model.RepuestoId);
            var resultado = await _service.AgregarProveedorARepuestoAsync(
                model.RepuestoId,
                model.ProveedorId,
                model.PrecioCompra,
                model.CodigoProveedor,
                model.Principal, SolicitanteId());

            if (!resultado.Exitoso)
            {
                ModelState.AddModelError(string.Empty, resultado.Mensaje);
                return await ProveedoresRechazados(model.RepuestoId);
            }
            TempData["Ok"] = resultado.Mensaje;

            return RedirectToAction(
                nameof(AdministrarProveedores),
                new { id = model.RepuestoId });
        }

        // ======================================
        // CAMBIAR PROVEEDOR PRINCIPAL
        // ======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("STOCK_PROVEEDOR_MODIFICAR")]
        public async Task<IActionResult> CambiarProveedorPrincipal(int proveedorRepuestoId)
        {
            var relacionResultado = await _service.ObtenerRelacionProveedorAsync(proveedorRepuestoId, SolicitanteId());

            if (!relacionResultado.Exitoso)
                return NotFound();

            var resultado = await _service.CambiarProveedorPrincipalAsync(proveedorRepuestoId, SolicitanteId());

            TempData[resultado.Exitoso ? "Ok" : "Error"] = resultado.Mensaje;

            return RedirectToAction(
                nameof(AdministrarProveedores),
                new { id = relacionResultado.Data!.RepuestoId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("STOCK_PROVEEDOR_MODIFICAR")]
        public async Task<IActionResult> ActualizarPrecio(
            int proveedorRepuestoId,
            decimal precioCompra)
        {
            var relacionResultado = await _service.ObtenerRelacionProveedorAsync(proveedorRepuestoId, SolicitanteId());

            if (!relacionResultado.Exitoso)
                return NotFound();

            ViewData["RelacionPrecioRechazada"] = proveedorRepuestoId;
            if (!ModelState.IsValid) return await ProveedoresRechazados(relacionResultado.Data!.RepuestoId);
            var resultado = await _service.ActualizarPrecioCompraAsync(
                proveedorRepuestoId,
                precioCompra, SolicitanteId());

            if (!resultado.Exitoso)
            {
                ModelState.AddModelError(string.Empty, resultado.Mensaje);
                return await ProveedoresRechazados(relacionResultado.Data!.RepuestoId);
            }
            TempData["Ok"] = resultado.Mensaje;

            return RedirectToAction(
                nameof(AdministrarProveedores),
                new { id = relacionResultado.Data!.RepuestoId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("STOCK_PROVEEDOR_MODIFICAR")]
        public async Task<IActionResult> EliminarProveedor(int proveedorRepuestoId)
        {
            var relacionResultado = await _service.ObtenerRelacionProveedorAsync(proveedorRepuestoId, SolicitanteId());

            if (!relacionResultado.Exitoso)
                return NotFound();

            var resultado = await _service.EliminarProveedorDelRepuestoAsync(proveedorRepuestoId, SolicitanteId());

            TempData[resultado.Exitoso ? "Ok" : "Error"] = resultado.Mensaje;

            return RedirectToAction(
                nameof(AdministrarProveedores),
                new { id = relacionResultado.Data!.RepuestoId });
        }

        // ======================================
        // CREAR
        // ======================================

        [AdminEfectivo]
        [Permiso("STOCK_CREAR")]
        public async Task<IActionResult> Crear()
        {
            await CargarProveedores();
            ViewBag.Categorias = await _categorias.ActivasAsync();

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AdminEfectivo]
        [Permiso("STOCK_CREAR")]
        public async Task<IActionResult> Crear([Bind("Id,SKU,Nombre,Marca,Modelo,Compatibilidad,CategoriaId,PrecioVenta,StockMinimo,StockActual,Recuperable")] Repuesto repuesto)
        {
            if (!ModelState.IsValid)
            {
                await CargarProveedores();
            ViewBag.Categorias = await _categorias.ActivasAsync();
                return View(repuesto);
            }

            var resultado = await _service.CrearRepuestoAsync(repuesto, SolicitanteId());

            if (!resultado.Exitoso)
            {
                ModelState.AddModelError(string.Empty, resultado.Mensaje);

                await CargarProveedores();
            ViewBag.Categorias = await _categorias.ActivasAsync();

                return View(repuesto);
            }

            TempData["Ok"] = resultado.Mensaje;

            return RedirectToAction(nameof(Index));
        }

        // ======================================
        // EDITAR
        // ======================================

        [AdminEfectivo]
        [Permiso("STOCK_MODIFICAR")]
        public async Task<IActionResult> Editar(int id)
        {
            var resultado = await _service.ObtenerRepuestoAsync(id, SolicitanteId());

            if (!resultado.Exitoso)
                return NotFound();

            await CargarProveedores();
            ViewBag.Categorias = await _categorias.ActivasAsync();

            return View(resultado.Data);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AdminEfectivo]
        [Permiso("STOCK_MODIFICAR")]
        public async Task<IActionResult> Editar([Bind("Id,SKU,Nombre,Marca,Modelo,Compatibilidad,CategoriaId,PrecioVenta,StockMinimo,Recuperable")] Repuesto repuesto)
        {
            if (!ModelState.IsValid)
            {
                await CargarProveedores();
            ViewBag.Categorias = await _categorias.ActivasAsync();
                return View(repuesto);
            }

            var resultado = await _service.EditarRepuestoAsync(repuesto, SolicitanteId());

            if (!resultado.Exitoso)
            {
                ModelState.AddModelError(string.Empty, resultado.Mensaje);

                await CargarProveedores();
            ViewBag.Categorias = await _categorias.ActivasAsync();

                return View(repuesto);
            }

            TempData["Ok"] = resultado.Mensaje;

            return RedirectToAction(nameof(Index));
        }

        // ======================================
        // CAMBIAR ESTADO
        // ======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [AdminEfectivo]
        [Permiso("STOCK_MODIFICAR")]
        public async Task<IActionResult> CambiarEstado(int id)
        {
            var resultado = await _service.CambiarEstadoAsync(id, SolicitanteId());

            TempData[resultado.Exitoso ? "Ok" : "Error"] = resultado.Mensaje;

            return RedirectToAction(nameof(Index));
        }

        // ======================================
        // INGRESO
        // ======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("STOCK_INGRESO_REGISTRAR")]
        public async Task<IActionResult> RegistrarIngreso(
            int repuestoId,
            int proveedorRepuestoId,
            int cantidad,
            decimal precioCompra,
            string? observaciones, Guid claveOperacion = default)
        {
            if (claveOperacion == Guid.Empty)
                ModelState.AddModelError("claveOperacion", "Falta una clave de operación válida. Vuelva a abrir el formulario.");
            if (!ModelState.IsValid)
            {
                return await MovimientoRechazado(repuestoId, nameof(RegistrarIngreso));
            }
            int usuarioId = SolicitanteId();

            var resultado = await _service.RegistrarIngresoAsync(
                repuestoId,
                proveedorRepuestoId,
                cantidad,
                precioCompra,
                usuarioId,
                observaciones, claveOperacion);

            if (!resultado.Exitoso)
            {
                ModelState.AddModelError(string.Empty, resultado.Mensaje);
                return await MovimientoRechazado(repuestoId, nameof(RegistrarIngreso));
            }
            TempData["Ok"] = resultado.Mensaje;

            return RedirectToAction(nameof(Detalle), new { id = repuestoId });
        }

        // ======================================
        // SALIDA
        // ======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("STOCK_SALIDA_REGISTRAR")]
        public async Task<IActionResult> RegistrarSalida(
            int repuestoId,
            int cantidad,
            int ordenTrabajoId,
            string? observaciones, Guid claveOperacion = default)
        {
            if (claveOperacion == Guid.Empty)
                ModelState.AddModelError("claveOperacion", "Falta una clave de operación válida. Vuelva a abrir el formulario.");
            if (!ModelState.IsValid)
            {
                return await MovimientoRechazado(repuestoId, nameof(RegistrarSalida));
            }
            int usuarioId = SolicitanteId();

            var resultado = await _service.RegistrarSalidaAsync(
                repuestoId,
                cantidad,
                usuarioId,
                observaciones,
                ordenTrabajoId, claveOperacion);

            if (!resultado.Exitoso)
            {
                ModelState.AddModelError(string.Empty, resultado.Mensaje);
                return await MovimientoRechazado(repuestoId, nameof(RegistrarSalida));
            }
            TempData["Ok"] = resultado.Mensaje;

            return RedirectToAction(nameof(Detalle), new { id = repuestoId });
        }

        // ======================================
        // AJUSTE
        // ======================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permiso("STOCK_AJUSTE_REGISTRAR")]
        public async Task<IActionResult> RegistrarAjuste(
            int repuestoId,
            int diferencia,
            string observaciones,
            int? loteRepuestoId = null, Guid claveOperacion = default)
        {
            if (claveOperacion == Guid.Empty)
                ModelState.AddModelError("claveOperacion", "Falta una clave de operación válida. Vuelva a abrir el formulario.");
            if (!ModelState.IsValid)
            {
                return await MovimientoRechazado(repuestoId, nameof(RegistrarAjuste));
            }
            int usuarioId = SolicitanteId();

            var resultado = await _service.RegistrarAjusteAsync(
                repuestoId,
                diferencia,
                usuarioId,
                observaciones,
                claveOperacion, loteRepuestoId);

            if (!resultado.Exitoso)
            {
                ModelState.AddModelError(string.Empty, resultado.Mensaje);
                return await MovimientoRechazado(repuestoId, nameof(RegistrarAjuste));
            }
            TempData["Ok"] = resultado.Mensaje;

            return RedirectToAction(nameof(Detalle), new { id = repuestoId });
        }

        // ======================================
        // HISTORIAL
        // ======================================

        [Permiso("STOCK_MOVIMIENTO_VER")]
        [Permiso("PROVEEDOR_VER")]
        public async Task<IActionResult> Movimientos(string? busqueda = null, int pagina = 1)
        {
            var resultado = await _service.ObtenerMovimientosAsync(SolicitanteId(), busqueda, ModelState.IsValid ? pagina : 1);

            if (!resultado.Exitoso)
            {
                TempData["Error"] = resultado.Mensaje;
                return View(new List<MovimientoStock>());
            }

            ViewData["Pagina"] = resultado.Data;
            return View(resultado.Data!.Items);
        }

        // ======================================
        // MÉTODOS PRIVADOS
        // ======================================

        private async Task<IActionResult> ProveedoresRechazados(int repuestoId)
        {
            if (!await _permisos.TienePermisoAsync(SolicitanteId(), "STOCK_PROVEEDOR_MODIFICAR")) return Forbid();
            if (ViewData["RelacionPrecioRechazada"] is int)
            {
                // PrecioCompra del alta y precioCompra de la fila comparten clave en ModelState.
                ViewData["EstadoPrecioFila"] = ModelState["precioCompra"];
                ModelState.Remove("precioCompra");
            }
            var resultado = await AdministrarProveedores(repuestoId);
            if (resultado is ViewResult vista) vista.ViewName = "AdministrarProveedores";
            return resultado;
        }

        private void PrepararClavesMovimiento()
        {
            foreach (var accion in new[] { nameof(RegistrarIngreso), nameof(RegistrarSalida), nameof(RegistrarAjuste) })
                ViewData["Clave" + accion] = ViewData["MovimientoRechazado"] as string == accion
                    ? ModelState["claveOperacion"]?.AttemptedValue ?? string.Empty
                    : Guid.NewGuid().ToString("D");
        }

        private async Task<IActionResult> MovimientoRechazado(int repuestoId, string accion)
        {
            // Direct calls do not execute MVC filters: retain the GET's permission boundary.
            if (!await _permisos.TienePermisoAsync(SolicitanteId(), "STOCK_VER")) return Forbid();
            ViewData["MovimientoRechazado"] = accion;
            var resultado = await Detalle(repuestoId);
            if (resultado is ViewResult vista && string.IsNullOrEmpty(vista.ViewName)) vista.ViewName = "Detalle";
            return resultado;
        }

        // Consulta MVC tecnica: solo utiliza la proyeccion sin datos comerciales.
        private async Task<IActionResult> ConsultaTecnica(int? id)
        {
            var resultado = await _service.ObtenerRepuestosTecnicosAsync(SolicitanteId(), id);
            if (!resultado.Exitoso) return Forbid();
            if (id.HasValue && resultado.Data!.Count == 0) return NotFound();
            ViewData["EsDetalle"] = id.HasValue;
            return View("ConsultaTecnica", resultado.Data);
        }

        private async Task CargarProveedores()
        {
            var resultado = await _proveedorService.ObtenerTodosAsync(SolicitanteId());

            if (!resultado.Exitoso)
            {
                ViewBag.Proveedores = new SelectList(
                    Enumerable.Empty<SelectListItem>());

                return;
            }

            ViewBag.Proveedores = new SelectList(
                resultado.Data!,
                "Id",
                "Nombre");
        }
        [HttpGet, AdminEfectivo, Permiso("STOCK_MODIFICAR")]
        public async Task<IActionResult> Compatibilidades(int id)
        {
            var resultado = await _service.ObtenerCompatibilidadesAsync(id, SolicitanteId());
            if (!resultado.Exitoso) return Forbid();
            return View(resultado.Data);
        }

        [HttpPost, ValidateAntiForgeryToken, AdminEfectivo, Permiso("STOCK_MODIFICAR")]
        public async Task<IActionResult> CambiarCompatibilidad(int repuestoId, int modeloId, bool agregar)
        {
            if (!ModelState.IsValid) return BadRequest();
            var resultado = await _service.CambiarCompatibilidadAsync(repuestoId, modeloId, agregar, SolicitanteId());
            TempData[resultado.Exitoso ? "Ok" : "Error"] = resultado.Mensaje;
            return RedirectToAction(nameof(Compatibilidades), new { id = repuestoId });
        }

        private int SolicitanteId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    }
}
