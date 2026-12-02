using System.Data;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services
{
    /// R07: circuito de compra a proveedor.
    /// La orden se arma en Borrador y, al confirmarse, genera el lote y el movimiento
    /// de ingreso que actualizan el stock. Una orden confirmada no se modifica.
    public class OrdenCompraService
    {
        private readonly MecaniCarContext _context;
        private readonly PermisoService _permisos;
        private readonly AuditoriaService _auditoria;

        public OrdenCompraService(MecaniCarContext context, PermisoService permisos, AuditoriaService auditoria)
        {
            _context = context;
            _permisos = permisos;
            _auditoria = auditoria;
        }

        //====================================
        // CONSULTAS
        //====================================

        public async Task<ServiceResult<List<OrdenCompra>>> ObtenerTodasAsync(int usuarioSolicitanteId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioSolicitanteId, "COMPRA_VER"))
                return ServiceResult<List<OrdenCompra>>.Error("Acceso denegado.");

            var ordenes = await _context.OrdenesCompra
                .Include(o => o.Proveedor)
                .Include(o => o.Items)
                .OrderByDescending(o => o.Id)
                .ToListAsync();

            return ServiceResult<List<OrdenCompra>>.Ok(ordenes);
        }

        public async Task<ServiceResult<OrdenCompra>> ObtenerPorIdAsync(int id, int usuarioSolicitanteId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioSolicitanteId, "COMPRA_VER"))
                return ServiceResult<OrdenCompra>.Error("Acceso denegado.");

            var orden = await ObtenerCompletaAsync(id);
            return orden == null
                ? ServiceResult<OrdenCompra>.Error("Orden de compra no encontrada.")
                : ServiceResult<OrdenCompra>.Ok(orden);
        }

        /// Opciones para los desplegables del alta; el controller no consulta la base.
        public Task<List<Proveedor>> ProveedoresActivosAsync() =>
            _context.Proveedores.Where(p => p.Activo).OrderBy(p => p.Nombre).ToListAsync();

        public Task<List<Repuesto>> RepuestosActivosAsync() =>
            _context.Repuestos.Where(r => r.Activo).OrderBy(r => r.Nombre).ToListAsync();

        private Task<OrdenCompra?> ObtenerCompletaAsync(int id) =>
            _context.OrdenesCompra
                .Include(o => o.Proveedor)
                .Include(o => o.RegistradaPorUsuario).ThenInclude(u => u.Persona)
                .Include(o => o.Items).ThenInclude(i => i.Repuesto)
                .FirstOrDefaultAsync(o => o.Id == id);

        //====================================
        // INFRAESTRUCTURA
        //====================================

        private async Task<ServiceResult> EjecutarAsync(Func<Task<ServiceResult>> accion)
        {
            if (_context.Database.CurrentTransaction != null)
                return ServiceResult.Error("La operación de compra requiere transacción propia.");
            await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                var resultado = await accion();
                if (!resultado.Exitoso)
                {
                    await tx.RollbackAsync();
                    _context.ChangeTracker.Clear();
                    return resultado;
                }
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return resultado;
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                if (Conflicto(ex)) return ServiceResult.Error("Conflicto de datos o concurrencia. Actualice antes de reintentar.");
                throw;
            }
        }

        private static bool Conflicto(Exception ex) =>
            ex is SqlException sql && sql.Number is 1205 or 1222 or 2601 or 2627 or 547 or 8152 or 2628 ||
            ex.InnerException != null && Conflicto(ex.InnerException);

        /// Tope por renglón: evita que una sola orden desborde el stock (int) del repuesto.
        private const int CantidadMaximaPorRenglon = 1_000_000;

        /// Techo del stock resultante. No es una regla de negocio: es la guarda de desborde,
        /// holgada respecto de int.MaxValue para que ninguna suma posterior quede al límite.
        private const int StockMaximoPorRepuesto = 100_000_000;

        /// Stock que quedaria al confirmar. En long: lo que puede desbordar es la suma, no
        /// cada sumando, y hay que poder verlo antes de aplicarla.
        private static long StockResultante(int stockActual, IEnumerable<int> cantidades) =>
            (long)stockActual + cantidades.Sum(c => (long)c);

        private static bool StockResultanteAdmitido(long resultante) =>
            resultante >= 0 && resultante <= StockMaximoPorRepuesto;

        /// Primer vínculo proveedor-repuesto dado de baja, si hay alguno; null si ninguno bloquea.
        /// Un vínculo inexistente no bloquea: la confirmación lo crea, que es el caso del
        /// primer ingreso de un repuesto por ese proveedor.
        private static ProveedorRepuesto? VinculoDesvinculado(IEnumerable<ProveedorRepuesto> vinculos) =>
            vinculos.FirstOrDefault(v => !v.Activo);

        /// Nombre del repuesto de un renglón, para que el mensaje diga de cuál se trata.
        private static string NombreDeRepuesto(OrdenCompra orden, int repuestoId) =>
            orden.Items.FirstOrDefault(i => i.RepuestoId == repuestoId)?.Repuesto?.Nombre ?? "un renglón";

        /// Mismo criterio que FacturaService: positivo, acotado y con dos decimales como máximo.
        private static bool ImporteValido(decimal monto) =>
            monto > 0 && monto <= 9999999999999999.99m && decimal.Round(monto, 2) == monto;

        /// Numeración correlativa bajo la transacción serializable de la operación.
        private async Task<string> SiguienteNumeroAsync()
        {
            var ultimo = await _context.OrdenesCompra.OrderByDescending(o => o.Id)
                .Select(o => o.Numero).FirstOrDefaultAsync();
            var n = int.TryParse(ultimo, out var valor) ? valor + 1 : 1;
            return n.ToString("D5");
        }

        //====================================
        // ALTA Y ARMADO
        //====================================

        public async Task<ServiceResult> CrearAsync(int proveedorId, TipoDocumentoCompra tipoDocumento,
            string? observaciones, int usuarioSolicitanteId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioSolicitanteId, "COMPRA_CREAR"))
                return ServiceResult.Error("Acceso denegado.");

            return await EjecutarAsync(async () =>
            {
                if (!await _context.Proveedores.AnyAsync(p => p.Id == proveedorId && p.Activo))
                    return ServiceResult.Error("Debe seleccionar un proveedor activo.");

                var orden = new OrdenCompra
                {
                    Numero = await SiguienteNumeroAsync(),
                    TipoDocumento = tipoDocumento,
                    Estado = EstadoOrdenCompra.Borrador,
                    Fecha = DateTime.UtcNow,
                    ProveedorId = proveedorId,
                    RegistradaPorUsuarioId = usuarioSolicitanteId,
                    Observaciones = observaciones?.Trim(),
                    Total = 0m
                };
                _context.OrdenesCompra.Add(orden);
                await _context.SaveChangesAsync();
                _auditoria.RegistrarOperacion("COMPRA_CREADA", "OrdenCompra", orden.Id, usuarioSolicitanteId);
                return ServiceResult.Ok($"Orden de compra {orden.Numero} creada. Agregue los repuestos.");
            });
        }

        public async Task<ServiceResult> AgregarItemAsync(int ordenId, int repuestoId, int cantidad,
            decimal precioCompra, decimal precioVenta, int usuarioSolicitanteId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioSolicitanteId, "COMPRA_CREAR"))
                return ServiceResult.Error("Acceso denegado.");
            if (cantidad <= 0) return ServiceResult.Error("La cantidad debe ser mayor a cero.");
            // Sin tope, una sola orden puede desbordar el stock (int) del repuesto.
            if (cantidad > CantidadMaximaPorRenglon)
                return ServiceResult.Error($"La cantidad no puede superar las {CantidadMaximaPorRenglon:N0} unidades por renglón.");
            if (!ImporteValido(precioCompra))
                return ServiceResult.Error("El precio de compra debe ser mayor a cero y tener hasta dos decimales.");
            if (precioVenta != 0 && !ImporteValido(precioVenta))
                return ServiceResult.Error("El precio de venta debe tener hasta dos decimales. Dejelo vacio para conservar el actual.");

            return await EjecutarAsync(async () =>
            {
                var orden = await _context.OrdenesCompra.Include(o => o.Items)
                    .FirstOrDefaultAsync(o => o.Id == ordenId);
                if (orden == null) return ServiceResult.Error("Orden de compra no encontrada.");
                if (orden.Estado != EstadoOrdenCompra.Borrador)
                    return ServiceResult.Error("Sólo se modifican órdenes en borrador.");

                var repuesto = await _context.Repuestos.FirstOrDefaultAsync(r => r.Id == repuestoId && r.Activo);
                if (repuesto == null) return ServiceResult.Error("Debe seleccionar un repuesto activo.");
                if (orden.Items.Any(i => i.RepuestoId == repuestoId))
                    return ServiceResult.Error("El repuesto ya figura en la orden.");

                orden.Items.Add(new OrdenCompraItem
                {
                    OrdenCompraId = orden.Id,
                    RepuestoId = repuestoId,
                    Cantidad = cantidad,
                    PrecioCompra = precioCompra,
                    PrecioVenta = precioVenta > 0 ? precioVenta : repuesto.PrecioVenta
                });
                orden.Total = orden.Items.Sum(i => i.Cantidad * i.PrecioCompra);
                _auditoria.RegistrarOperacion("COMPRA_ITEM_AGREGADO", "OrdenCompra", orden.Id, usuarioSolicitanteId);
                return ServiceResult.Ok("Repuesto agregado a la orden.");
            });
        }

        public async Task<ServiceResult> QuitarItemAsync(int ordenId, int itemId, int usuarioSolicitanteId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioSolicitanteId, "COMPRA_CREAR"))
                return ServiceResult.Error("Acceso denegado.");

            return await EjecutarAsync(async () =>
            {
                var orden = await _context.OrdenesCompra.Include(o => o.Items)
                    .FirstOrDefaultAsync(o => o.Id == ordenId);
                if (orden == null) return ServiceResult.Error("Orden de compra no encontrada.");
                if (orden.Estado != EstadoOrdenCompra.Borrador)
                    return ServiceResult.Error("Sólo se modifican órdenes en borrador.");

                var item = orden.Items.FirstOrDefault(i => i.Id == itemId);
                if (item == null) return ServiceResult.Error("Renglón no encontrado.");

                orden.Items.Remove(item);
                _context.OrdenCompraItems.Remove(item);
                orden.Total = orden.Items.Sum(i => i.Cantidad * i.PrecioCompra);
                _auditoria.RegistrarOperacion("COMPRA_ITEM_QUITADO", "OrdenCompra", orden.Id, usuarioSolicitanteId);
                return ServiceResult.Ok("Renglón quitado.");
            });
        }

        //====================================
        // CONFIRMACIÓN: ES LO QUE MUEVE EL STOCK
        //====================================

        public async Task<ServiceResult> ConfirmarAsync(int ordenId, int usuarioSolicitanteId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioSolicitanteId, "COMPRA_CONFIRMAR"))
                return ServiceResult.Error("Acceso denegado.");

            return await EjecutarAsync(async () =>
            {
                var orden = await _context.OrdenesCompra
                    .Include(o => o.Items).ThenInclude(i => i.Repuesto)
                    .FirstOrDefaultAsync(o => o.Id == ordenId);

                if (orden == null) return ServiceResult.Error("Orden de compra no encontrada.");
                if (orden.Estado != EstadoOrdenCompra.Borrador)
                    return ServiceResult.Error("La orden ya fue confirmada o anulada.");
                if (orden.Items.Count == 0)
                    return ServiceResult.Error("Debe ingresar al menos un repuesto en la compra.");

                // El proveedor y los repuestos se validan al armar el borrador, pero pueden
                // haberse dado de baja entre el borrador y la confirmacion: si no se revisa de
                // nuevo, la confirmacion ingresa stock a nombre de alguien inactivo.
                if (!await _context.Proveedores.AnyAsync(p => p.Id == orden.ProveedorId && p.Activo))
                    return ServiceResult.Error("El proveedor de la orden ya no está activo.");

                var inactivo = orden.Items.FirstOrDefault(i => i.Repuesto == null || !i.Repuesto.Activo);
                if (inactivo != null)
                    return ServiceResult.Error(
                        $"El repuesto \"{inactivo.Repuesto?.Nombre ?? "de un renglón"}\" ya no está activo.");

                // El tope por renglon no alcanza: lo que puede desbordar es el stock RESULTANTE,
                // que suma lo que ya habia mas todos los renglones de esta orden. Se verifica en
                // long, antes de tocar una sola existencia, para no quedar a mitad de camino.
                foreach (var grupo in orden.Items.GroupBy(i => i.RepuestoId))
                {
                    var repuesto = grupo.First().Repuesto!;
                    var resultante = StockResultante(repuesto.StockActual, grupo.Select(i => i.Cantidad));
                    if (!StockResultanteAdmitido(resultante))
                        return ServiceResult.Error(
                            $"La compra dejaría el stock de \"{repuesto.Nombre}\" en {resultante:N0} unidades, " +
                            $"por encima del máximo admitido ({StockMaximoPorRepuesto:N0}).");
                }

                // El vinculo proveedor-repuesto tambien puede haberse dado de baja entre el
                // borrador y la confirmacion. Desvincular es una decision comercial (deja
                // FechaBaja y saca el Principal): si la confirmacion lo reusara tal cual,
                // la compra entraria por una relacion que el taller ya habia cerrado, y el
                // alta por la pantalla de Stock -- el unico camino que la reactiva y lo
                // audita -- quedaria salteado. Se verifica antes de tocar existencias.
                var repuestosDeLaOrden = orden.Items.Select(i => i.RepuestoId).Distinct().ToList();
                var vinculos = await _context.ProveedorRepuestos
                    .Where(pr => pr.ProveedorId == orden.ProveedorId && repuestosDeLaOrden.Contains(pr.RepuestoId))
                    .ToListAsync();

                var desvinculado = VinculoDesvinculado(vinculos);
                if (desvinculado != null)
                    return ServiceResult.Error(
                        $"La relación comercial con el proveedor para \"{NombreDeRepuesto(orden, desvinculado.RepuestoId)}\" " +
                        "está desvinculada. Reactívela desde el repuesto antes de confirmar la compra.");

                foreach (var item in orden.Items)
                {
                    // Vínculo proveedor-repuesto: se crea o se actualiza el precio de compra vigente.
                    var vinculo = vinculos.FirstOrDefault(v => v.RepuestoId == item.RepuestoId);

                    if (vinculo == null)
                    {
                        vinculo = new ProveedorRepuesto
                        {
                            ProveedorId = orden.ProveedorId,
                            RepuestoId = item.RepuestoId,
                            PrecioCompraActual = item.PrecioCompra
                        };
                        _context.ProveedorRepuestos.Add(vinculo);
                        await _context.SaveChangesAsync();
                        vinculos.Add(vinculo);
                    }
                    else
                    {
                        vinculo.PrecioCompraActual = item.PrecioCompra;
                    }

                    var lote = new LoteRepuesto
                    {
                        CodigoLote = $"OC{orden.Numero}-{item.RepuestoId}",
                        RepuestoId = item.RepuestoId,
                        ProveedorRepuestoId = vinculo.Id,
                        CantidadIngresada = item.Cantidad,
                        CantidadDisponible = item.Cantidad,
                        PrecioCompra = item.PrecioCompra,
                        FechaIngreso = DateTime.UtcNow
                    };
                    _context.LotesRepuesto.Add(lote);

                    var movimiento = new MovimientoStock
                    {
                        RepuestoId = item.RepuestoId,
                        ProveedorRepuestoId = vinculo.Id,
                        Cantidad = item.Cantidad,
                        Fecha = DateTime.UtcNow,
                        Tipo = TipoMovimientoStock.IngresoCompra,
                        RealizadoPorUsuarioId = usuarioSolicitanteId,
                        Observaciones = $"Orden de compra {orden.Numero}"
                    };
                    _context.MovimientosStock.Add(movimiento);
                    await _context.SaveChangesAsync();

                    _context.MovimientosStockLote.Add(new MovimientoStockLote
                    {
                        MovimientoStockId = movimiento.Id,
                        LoteRepuestoId = lote.Id,
                        Cantidad = item.Cantidad
                    });

                    // Actualización automática de existencias y del precio de venta vigente.
                    item.Repuesto.StockActual += item.Cantidad;
                    if (item.PrecioVenta > 0) item.Repuesto.PrecioVenta = item.PrecioVenta;
                }

                orden.Estado = EstadoOrdenCompra.Confirmada;
                orden.FechaConfirmacion = DateTime.UtcNow;
                orden.Total = orden.Items.Sum(i => i.Cantidad * i.PrecioCompra);

                _auditoria.RegistrarOperacion("COMPRA_CONFIRMADA", "OrdenCompra", orden.Id, usuarioSolicitanteId,
                    $"Total {orden.Total:N2}; {orden.Items.Count} renglón/es ingresados al stock.");
                return ServiceResult.Ok($"Orden {orden.Numero} confirmada. El stock fue actualizado.");
            });
        }

        public async Task<ServiceResult> AnularAsync(int ordenId, int usuarioSolicitanteId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioSolicitanteId, "COMPRA_ANULAR"))
                return ServiceResult.Error("Acceso denegado.");

            return await EjecutarAsync(async () =>
            {
                var orden = await _context.OrdenesCompra.FirstOrDefaultAsync(o => o.Id == ordenId);
                if (orden == null) return ServiceResult.Error("Orden de compra no encontrada.");
                if (orden.Estado == EstadoOrdenCompra.Confirmada)
                    return ServiceResult.Error("Una orden confirmada ya movió stock: no se anula, se ajusta por movimiento.");
                if (orden.Estado == EstadoOrdenCompra.Anulada)
                    return ServiceResult.Error("La orden ya está anulada.");

                orden.Estado = EstadoOrdenCompra.Anulada;
                _auditoria.RegistrarOperacion("COMPRA_ANULADA", "OrdenCompra", orden.Id, usuarioSolicitanteId);
                return ServiceResult.Ok($"Orden {orden.Numero} anulada.");
            });
        }
    }
}
