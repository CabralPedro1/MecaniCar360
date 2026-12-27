using System.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services
{
    public partial class FacturaService
    {
        public const string PatenteAnular = "FACTURA_ANULAR";

        /// Corrige un cobro mal cargado: el pago queda anulado (no se borra) y la factura vuelve a tener saldo.
        public Task<ServiceResult> AnularPagoAsync(int facturaId, int pagoId, string? motivo, int usuarioId) =>
            AnularAsync(facturaId, motivo, usuarioId, async (factura, texto) =>
            {
                var pagos = await _context.Pagos.Where(p => p.FacturaId == factura.Id).ToListAsync();
                var pago = pagos.SingleOrDefault(p => p.Id == pagoId);
                if (pago == null) return ServiceResult.Error("El pago no pertenece a esta factura.");
                if (pago.Estado != EstadoPago.Pagado) return ServiceResult.Error("El pago ya está anulado.");
                pago.Estado = EstadoPago.Anulado;
                factura.Estado = EstadoSegunPagos(factura.Total, pagos);
                await RegistrarAnulacionAsync(factura, pago.Id, texto, usuarioId);
                await _notificaciones.ClienteAsync(factura.OrdenTrabajoId, "Pago anulado", TipoRecursoNotificacion.FacturaPropia, factura.Id);
                _auditoria.RegistrarOperacion("PAGO_ANULADO", "Pago", pago.Id, usuarioId, FormattableString.Invariant(
                    $"Orden #{factura.OrdenTrabajoId}; factura #{factura.Id}; importe: {pago.Monto:0.00}. Motivo: {texto}"));
                return ServiceResult.Ok("Pago anulado. La factura vuelve a tener saldo: registre el pago correcto.");
            });

        /// Libera la orden para emitir otra factura. Los cobros se anulan antes, uno por uno, para que nadie anule
        /// una factura sin advertir que hay dinero recibido.
        public Task<ServiceResult> AnularFacturaAsync(int facturaId, string? motivo, int usuarioId) =>
            AnularAsync(facturaId, motivo, usuarioId, async (factura, texto) =>
            {
                if (await _context.Pagos.AnyAsync(p => p.FacturaId == factura.Id && p.Estado == EstadoPago.Pagado))
                    return ServiceResult.Error("La factura tiene pagos registrados: anúlelos primero.");
                factura.Estado = EstadoFactura.Anulada;
                await RegistrarAnulacionAsync(factura, null, texto, usuarioId);
                await _notificaciones.ClienteAsync(factura.OrdenTrabajoId, "Factura anulada", TipoRecursoNotificacion.FacturaPropia, factura.Id);
                _auditoria.RegistrarOperacion("FACTURA_ANULADA", "Factura", factura.Id, usuarioId, FormattableString.Invariant(
                    $"Orden #{factura.OrdenTrabajoId}; total: {factura.Total:0.00}. Motivo: {texto}"));
                return ServiceResult.Ok("Factura anulada. Puede emitir otra desde la orden.");
            });

        /// Con pagos anulados la factura vuelve a "Emitida" salvo que lo que queda alcance el total.
        internal static EstadoFactura EstadoSegunPagos(decimal total, IEnumerable<Pago> pagos) =>
            pagos.Where(p => p.Estado == EstadoPago.Pagado).Sum(p => p.Monto) >= total ? EstadoFactura.Pagada : EstadoFactura.Emitida;

        internal static string? MotivoInvalido(string? motivo) => motivo?.Trim().Length is >= 5 and <= 500
            ? null : "Indique el motivo de la anulación (entre 5 y 500 caracteres).";

        private async Task RegistrarAnulacionAsync(Factura factura, int? pagoId, string motivo, int usuarioId)
        {
            _context.AnulacionesCobro.Add(new AnulacionCobro
            {
                FacturaId = factura.Id, PagoId = pagoId, Motivo = motivo, Fecha = DateTime.Now, UsuarioId = usuarioId
            });
            await _context.SaveChangesAsync();
        }

        private async Task<ServiceResult> AnularAsync(int facturaId, string? motivo, int usuarioId,
            Func<Factura, string, Task<ServiceResult>> anular)
        {
            if (await UsuarioAsync(usuarioId, PatenteAnular) == null)
                return ServiceResult.Error("No tiene permiso para anular facturas ni pagos.");
            if (MotivoInvalido(motivo) is { } invalido) return ServiceResult.Error(invalido);
            var ordenId = await _context.Facturas.Where(f => f.Id == facturaId)
                .Select(f => (int?)f.OrdenTrabajoId).FirstOrDefaultAsync();
            if (!ordenId.HasValue) return ServiceResult.Error("La factura no existe o ya está anulada.");
            await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                // Mismo orden de bloqueo que emisión, pago y entrega: primero la orden, después la factura.
                var orden = await _context.OrdenesTrabajo.FromSqlInterpolated(
                    $"SELECT * FROM [OrdenesTrabajo] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {ordenId.Value}").FirstAsync();
                await _context.Entry(orden).ReloadAsync();
                var factura = await _context.Facturas.FromSqlInterpolated(
                    $"SELECT * FROM [Facturas] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {facturaId}").FirstOrDefaultAsync();
                if (factura == null) return ServiceResult.Error("La factura ya está anulada.");
                await _context.Entry(factura).ReloadAsync();
                if (orden.EstadoActual == EstadoOrden.Entregado || await _context.IngresosVehiculo
                        .AnyAsync(i => i.Id == orden.IngresoVehiculoId && i.FechaEgreso != null))
                    return ServiceResult.Error("El vehículo ya se entregó: la factura y sus pagos no pueden anularse.");
                var resultado = await anular(factura, motivo!.Trim());
                if (!resultado.Exitoso) return resultado;
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return resultado;
            }
            catch (Exception ex) when (Conflicto(ex))
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Error("Otro usuario actualizó la factura. Revise su estado antes de reintentar.");
            }
            catch
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                throw;
            }
        }
    }
}
