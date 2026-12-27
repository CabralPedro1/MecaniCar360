using System.Data;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using MecaniCar360.Patterns.State;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services
{
    /// <summary>
    /// Cierre de órdenes sin reparación y cancelación de reparaciones (patente ORDEN_CERRAR: ADMIN y CAJA).
    /// La orden pasa a Finalizado (cierre técnico, sin FechaFin ni garantía) y el CierreOrden registra motivo,
    /// responsable, estados y las cantidades facturables. El estado lo gobierna el patrón State; el stock se
    /// repone con movimientos ReintegroOrdenTrabajo; nada se elimina.
    /// </summary>
    public class CierreOrdenService
    {
        private readonly MecaniCarContext _context;
        private readonly PermisoService _permisos;
        private readonly AuditoriaService _auditoria;
        private readonly NotificacionService _notificaciones;
        private readonly StockService _stock;
        private readonly OrdenStateService _estados;
        private readonly AvisosClienteService? _avisos;

        public CierreOrdenService(MecaniCarContext context, PermisoService permisos, AuditoriaService auditoria,
            NotificacionService notificaciones, StockService stock, OrdenStateService estados,
            AvisosClienteService? avisos = null)
        {
            _avisos = avisos;
            _context = context;
            _permisos = permisos;
            _auditoria = auditoria;
            _notificaciones = notificaciones;
            _stock = stock;
            _estados = estados;
        }

        public virtual async Task<ServiceResult<CierreOrdenFormulario>> ObtenerFormularioAsync(int ordenTrabajoId, int usuarioId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioId, "ORDEN_CERRAR"))
                return ServiceResult<CierreOrdenFormulario>.Error("No tiene permiso para cerrar órdenes.");
            var orden = await _context.OrdenesTrabajo.AsNoTracking().Include(o => o.Factura).Include(o => o.Cierre)
                .FirstOrDefaultAsync(o => o.Id == ordenTrabajoId);
            if (orden == null) return ServiceResult<CierreOrdenFormulario>.Error("Orden no encontrada.");
            var error = Validar(orden);
            if (error != null) return ServiceResult<CierreOrdenFormulario>.Error(error);
            var (trabajos, _) = await TrabajosAprobadosAsync(orden.Id);
            var comprometido = await _stock.ComprometidoNetoAsync(orden.Id);
            var ids = comprometido.Keys.ToList();
            var repuestos = await _context.Repuestos.AsNoTracking().Where(r => ids.Contains(r.Id)).OrderBy(r => r.Nombre).ToListAsync();
            var ultima = await _context.PresupuestoVersiones.AsNoTracking().Where(v => v.Presupuesto.OrdenTrabajoId == orden.Id)
                .OrderByDescending(v => v.NumeroVersion).Select(v => (EstadoPresupuestoVersion?)v.Decision).FirstOrDefaultAsync();
            return ServiceResult<CierreOrdenFormulario>.Ok(new CierreOrdenFormulario
            {
                OrdenTrabajoId = orden.Id, EstadoActual = orden.EstadoActual,
                ResultadoPrevisto = ResultadoPara(orden.EstadoActual),
                CostoDiagnostico = orden.CostoDiagnostico,
                DiagnosticoCobrable = await _context.Diagnosticos.AsNoTracking().AnyAsync(d => d.OrdenTrabajoId == orden.Id && d.DescripcionActual != "") &&
                    orden.CostoDiagnostico is > 0,
                AmpliacionPendiente = ultima == EstadoPresupuestoVersion.Pendiente && await TieneAprobadaAsync(orden.Id),
                Trabajos = trabajos,
                Materiales = repuestos.Select(r => new MaterialCierre(r.Id, r.SKU, r.Nombre, r.Recuperable, comprometido[r.Id])).ToList()
            });
        }

        public virtual async Task<ServiceResult> CerrarAsync(CerrarOrdenRequest solicitud, int usuarioId)
        {
            if (solicitud == null) return ServiceResult.Error("Solicitud inválida.");
            if (!await _permisos.TienePermisoAsync(usuarioId, "ORDEN_CERRAR"))
                return ServiceResult.Error("No tiene permiso para cerrar órdenes.");
            if (!Enum.IsDefined(solicitud.Motivo)) return ServiceResult.Error("Seleccione un motivo de cierre válido.");
            var detalle = solicitud.Detalle?.Trim();
            if (string.IsNullOrWhiteSpace(detalle) || detalle.Length > 1000)
                return ServiceResult.Error("Indique el motivo del cierre con hasta 1000 caracteres.");
            if (solicitud.Realizadas.Any(r => r.Value < 0) || solicitud.Utilizadas.Any(u => u.Value < 0))
                return ServiceResult.Error("Las cantidades no pueden ser negativas.");

            await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                // Mismo orden de bloqueo que presupuesto, factura y entrega: primero la OT.
                var orden = await _context.OrdenesTrabajo.FromSqlInterpolated(
                    $"SELECT * FROM [OrdenesTrabajo] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {solicitud.OrdenTrabajoId}")
                    .FirstOrDefaultAsync();
                if (orden == null) return ServiceResult.Error("Orden no encontrada.");
                await _context.Entry(orden).ReloadAsync();
                await _context.Entry(orden).Reference(o => o.Factura).LoadAsync();
                await _context.Entry(orden).Reference(o => o.Cierre).LoadAsync();
                var error = Validar(orden);
                if (error != null) return await Rechazar(tx, error);
                var usuario = await _context.Usuarios.AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == usuarioId && u.Activo && u.Persona.Activo);
                if (usuario == null) return await Rechazar(tx, "Usuario inactivo o sin permisos para esta operación.");

                // Trabajos declarados: sólo ítems de la última versión aprobada, entre 0 y la cantidad aprobada.
                var (trabajos, _) = await TrabajosAprobadosAsync(orden.Id);
                if (solicitud.Realizadas.Keys.Any(id => trabajos.All(t => t.ItemId != id)))
                    return await Rechazar(tx, "Algún trabajo informado no pertenece al alcance aprobado de la orden.");
                var items = new List<CierreOrdenItem>();
                foreach (var trabajo in trabajos.OrderBy(t => t.ItemId))
                {
                    if (!solicitud.Realizadas.TryGetValue(trabajo.ItemId, out var informada) || informada is null)
                        return await Rechazar(tx, $"Informe la cantidad realizada de '{trabajo.Descripcion}' (0 si no se realizó).");
                    var realizada = informada.Value;
                    if (realizada > trabajo.CantidadAprobada)
                        return await Rechazar(tx, $"La cantidad realizada de '{trabajo.Descripcion}' supera la aprobada.");
                    items.Add(new CierreOrdenItem { PresupuestoVersionItemId = trabajo.ItemId, CantidadRealizada = realizada });
                }

                // Material: se cobra lo declarado como utilizado o instalado (cualquiera sea su clasificación); sólo lo no utilizado o efectivamente devuelto vuelve al inventario.
                var comprometido = await _stock.ComprometidoNetoAsync(orden.Id);
                if (solicitud.Utilizadas.Keys.Any(id => !comprometido.ContainsKey(id)))
                    return await Rechazar(tx, "Algún material informado no está comprometido en la orden.");
                var materiales = new List<CierreOrdenMaterial>();
                // Cantidad autorizada por repuesto en la última versión aprobada: lo utilizado nunca puede superarla.
                var vigente = await _context.PresupuestoVersiones.AsNoTracking().Include(v => v.Items)
                    .Where(v => v.Presupuesto.OrdenTrabajoId == orden.Id && v.Decision == EstadoPresupuestoVersion.Aprobado)
                    .OrderByDescending(v => v.NumeroVersion).FirstOrDefaultAsync();
                var autorizadas = (vigente?.Items ?? []).Where(i => i.RepuestoId.HasValue)
                    .GroupBy(i => i.RepuestoId!.Value).ToDictionary(g => g.Key, g => g.Sum(i => (long)i.Cantidad));
                foreach (var repuestoId in comprometido.Keys.OrderBy(id => id))
                {
                    var total = comprometido[repuestoId];
                    if (!solicitud.Utilizadas.TryGetValue(repuestoId, out var declarada) || declarada is null)
                        return await Rechazar(tx, "Informe la cantidad utilizada de cada material comprometido (0 si no se utilizó).");
                    var utilizada = declarada.Value;
                    if (utilizada > total)
                        return await Rechazar(tx, "La cantidad utilizada supera el material comprometido en la orden.");
                    if (utilizada > autorizadas.GetValueOrDefault(repuestoId))
                        return await Rechazar(tx, "La cantidad utilizada supera la autorizada en el presupuesto aprobado: no se factura material no autorizado. Regularice la diferencia mediante una ampliación aprobada o declare sólo lo autorizado.");
                    var reintegrar = total - utilizada;
                    if (reintegrar > 0)
                    {
                        var resultado = await _stock.ReintegrarAOrdenAsync(orden.Id, repuestoId, reintegrar, usuarioId,
                            $"Cierre de la orden #{orden.Id}: material no utilizado o recuperable.");
                        if (!resultado.Exitoso) return await Rechazar(tx, resultado.Mensaje);
                    }
                    materiales.Add(new CierreOrdenMaterial
                    {
                        RepuestoId = repuestoId, CantidadComprometida = total, CantidadUtilizada = utilizada, CantidadReintegrada = reintegrar
                    });
                }

                // Una ampliación sin decidir no puede quedar abierta sobre una orden cerrada: se registra como rechazada.
                var ultima = await _context.PresupuestoVersiones.Include(v => v.Presupuesto)
                    .Where(v => v.Presupuesto.OrdenTrabajoId == orden.Id).OrderByDescending(v => v.NumeroVersion).FirstOrDefaultAsync();
                if (ultima is { Decision: EstadoPresupuestoVersion.Pendiente })
                {
                    var conAprobada = await TieneAprobadaAsync(orden.Id);
                    ultima.Decision = EstadoPresupuestoVersion.Rechazado;
                    ultima.FechaDecision = DateTime.Now;
                    ultima.DecididaPorUsuarioId = usuarioId;
                    ultima.MotivoRechazo = "Orden cerrada sin resolver la versión pendiente.";
                    ultima.Presupuesto.Estado = conAprobada ? EstadoPresupuesto.Aprobado : EstadoPresupuesto.Rechazado;
                    ultima.Presupuesto.MotivoRechazo = conAprobada ? null : ultima.MotivoRechazo;
                    ultima.Presupuesto.FechaUltimaModificacion = ultima.FechaDecision.Value;
                }

                var anterior = orden.EstadoActual;
                _estados.CambiarEstado(orden, EstadoOrden.Finalizado);
                orden.HistorialEstados.Last().MecanicoId = null;
                var cierre = new CierreOrden
                {
                    OrdenTrabajoId = orden.Id, EstadoAnterior = anterior, EstadoResultante = orden.EstadoActual,
                    Resultado = ResultadoPara(anterior), Motivo = solicitud.Motivo, Detalle = detalle,
                    UsuarioId = usuarioId, Fecha = DateTime.Now, Items = items, Materiales = materiales
                };
                _context.CierresOrden.Add(cierre);
                await _context.SaveChangesAsync();
                _auditoria.RegistrarOperacion("CAMBIO_ESTADO_ORDEN", "OrdenTrabajo", orden.Id, usuarioId, $"Estado: {anterior} -> {orden.EstadoActual}.");
                _auditoria.RegistrarOperacion("ORDEN_CERRADA", "CierreOrden", cierre.Id, usuarioId,
                    $"Orden #{orden.Id}; resultado: {cierre.Resultado}; motivo: {cierre.Motivo}; estado anterior: {anterior}.");
                await _notificaciones.ClienteAsync(orden.Id, "Orden de trabajo cerrada", TipoRecursoNotificacion.OrdenPropia, orden.Id);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult.Ok((cierre.Resultado == ResultadoCierreOrden.ReparacionCancelada
                    ? "Reparación cancelada. Emita la factura con lo realizado y utilizado."
                    : "Orden cerrada sin reparación. Emita la factura con lo realizado y utilizado.") +
                    AvisosClienteService.ParaElEmpleado(_avisos == null ? null : await _avisos.VehiculoParaRetirarAsync(orden.Id, false)));
            }
            catch (Exception ex) when (EsConflicto(ex))
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Error("La operación coincidió con otro cambio. Actualice la pantalla y revise el estado antes de reintentar.");
            }
            catch
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                throw;
            }
        }

        private async Task<ServiceResult> Rechazar(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction tx, string mensaje)
        {
            await tx.RollbackAsync();
            _context.ChangeTracker.Clear();
            return ServiceResult.Error(mensaje);
        }

        private static string? Validar(OrdenTrabajo orden)
        {
            if (orden.Cierre != null) return "La orden ya fue cerrada.";
            if (orden.FechaFin.HasValue || !orden.Estado.AdmiteCierre)
                return "La orden no admite cierre ni cancelación en su estado actual.";
            if (orden.Factura != null) return "La orden ya tiene factura.";
            return null;
        }

        private static ResultadoCierreOrden ResultadoPara(EstadoOrden anterior) =>
            anterior == EstadoOrden.EnReparacion ? ResultadoCierreOrden.ReparacionCancelada
            : anterior == EstadoOrden.Rechazado ? ResultadoCierreOrden.PresupuestoInicialRechazado
            : ResultadoCierreOrden.CerradaSinReparacion;

        private Task<bool> TieneAprobadaAsync(int ordenId) => _context.PresupuestoVersiones.AsNoTracking()
            .AnyAsync(v => v.Presupuesto.OrdenTrabajoId == ordenId && v.Decision == EstadoPresupuestoVersion.Aprobado);

        // Trabajos (ítems sin repuesto) de la última versión aprobada.
        private async Task<(List<TrabajoCierre>, int?)> TrabajosAprobadosAsync(int ordenId)
        {
            var version = await _context.PresupuestoVersiones.AsNoTracking().Include(v => v.Items)
                .Where(v => v.Presupuesto.OrdenTrabajoId == ordenId && v.Decision == EstadoPresupuestoVersion.Aprobado)
                .OrderByDescending(v => v.NumeroVersion).FirstOrDefaultAsync();
            if (version == null) return (new List<TrabajoCierre>(), null);
            return (version.Items.Where(i => !i.RepuestoId.HasValue).OrderBy(i => i.Id)
                .Select(i => new TrabajoCierre(i.Id, i.Descripcion, i.Cantidad, i.PrecioUnitario)).ToList(), version.Id);
        }

        private static bool EsConflicto(Exception ex) =>
            ex is SqlException sql && sql.Number is 1205 or 1222 or 2601 or 2627 ||
            ex.InnerException != null && EsConflicto(ex.InnerException);
    }
}
