using System.Data;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Patterns.Strategy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services
{
    public partial class FacturaService
    {
        private readonly MecaniCarContext _context;
        private readonly NotificacionService _notificaciones;
        private readonly AuditoriaService _auditoria;
        private readonly PermisoService _permisos;
        public FacturaService(MecaniCarContext context, PermisoService permisos, AuditoriaService auditoria, NotificacionService notificaciones)
        {
            _context = context;
            _notificaciones = notificaciones;
            _auditoria = auditoria;
            _permisos = permisos;
        }

        public async Task<ServiceResult<Pagina<Factura>>> ListarAsync(int usuarioId, string? busqueda = null, int pagina = 1)
        {
            if (await UsuarioAsync(usuarioId, "FACTURA_VER") == null)
                return ServiceResult<Pagina<Factura>>.Error("No tiene permiso para consultar facturas.");
            var consulta = Consulta(incluirAnuladas: true);
            foreach (var palabra in Pagina<Factura>.Palabras(busqueda))
            {
                var orden = int.TryParse(palabra.TrimStart('#'), out var n) ? n : 0;
                consulta = consulta.Where(f => f.OrdenTrabajoId == orden || f.NumeroFactura.Contains(palabra) ||
                    f.OrdenTrabajo.IngresoVehiculo.ClienteNombreSnapshot.Contains(palabra) ||
                    f.OrdenTrabajo.IngresoVehiculo.VehiculoPatenteSnapshot.Contains(palabra));
            }
            return ServiceResult<Pagina<Factura>>.Ok(await Pagina<Factura>.CrearAsync(
                consulta.OrderByDescending(f => f.FechaEmision).ThenByDescending(f => f.Id), pagina, busqueda));
        }

        public async Task<ServiceResult<List<Factura>>> MisFacturasAsync(int usuarioId)
        {
            var usuario = await UsuarioAsync(usuarioId, "CLIENTE_FACTURA_VER");
            if (usuario == null) return ServiceResult<List<Factura>>.Error("No tiene permiso para consultar sus facturas.");
            return ServiceResult<List<Factura>>.Ok(await Consulta(incluirAnuladas: true)
                .Where(f => f.OrdenTrabajo.IngresoVehiculo.Turno.ClienteId == usuario.PersonaId)
                .OrderByDescending(f => f.FechaEmision).ThenByDescending(f => f.Id).ToListAsync());
        }

        public Task<ServiceResult<Factura>> ObtenerAsync(int ordenTrabajoId, int usuarioId) =>
            ConsultarAsync(Consulta().Where(f => f.OrdenTrabajoId == ordenTrabajoId), usuarioId, "FACTURA_VER");

        public Task<ServiceResult<Factura>> ObtenerPorIdAsync(int facturaId, int usuarioId) =>
            ConsultarAsync(Consulta(incluirAnuladas: true).Where(f => f.Id == facturaId), usuarioId, "FACTURA_VER");

        public Task<ServiceResult<Factura>> ObtenerPropiaAsync(int facturaId, int usuarioId) =>
            ConsultarAsync(Consulta(incluirAnuladas: true).Where(f => f.Id == facturaId), usuarioId, "CLIENTE_FACTURA_VER", true);

        public Task<ServiceResult<Factura>> ObtenerPorOrdenPropiaAsync(int ordenTrabajoId, int usuarioId) =>
            ConsultarAsync(Consulta().Where(f => f.OrdenTrabajoId == ordenTrabajoId), usuarioId, "CLIENTE_FACTURA_VER", true);

        public Task<ServiceResult<Factura>> ObtenerParaPagoAsync(int facturaId, int usuarioId) =>
            ConsultarAsync(Consulta().Where(f => f.Id == facturaId), usuarioId, "PAGO_REGISTRAR");

        public Task<ServiceResult<Factura>> ObtenerPagosAsync(int facturaId, int usuarioId) =>
            ConsultarAsync(Consulta(incluirAnuladas: true).Where(f => f.Id == facturaId), usuarioId, "PAGO_VER");

        private async Task<ServiceResult<Factura>> ConsultarAsync(IQueryable<Factura> consulta,
            int usuarioId, string patente, bool propia = false)
        {
            var usuario = await UsuarioAsync(usuarioId, patente);
            if (usuario == null) return ServiceResult<Factura>.Error("No tiene acceso a esta factura.");
            if (propia)
                consulta = consulta.Where(f => f.OrdenTrabajo.IngresoVehiculo.Turno.ClienteId == usuario.PersonaId);
            // El cliente ve los pagos de su factura; el personal requiere permiso de pagos.
            if (propia || patente is "PAGO_VER" or "PAGO_REGISTRAR" ||
                await _permisos.TienePermisoAsync(usuarioId, "PAGO_VER") ||
                await _permisos.TienePermisoAsync(usuarioId, "PAGO_REGISTRAR"))
                consulta = consulta.Include(f => f.Pagos).ThenInclude(p => p.RegistradoPorUsuario);
            // El motivo de una anulación es interno: el cliente ve el estado, no la explicación del taller.
            if (!propia) consulta = consulta.Include(f => f.Anulaciones).ThenInclude(a => a.Usuario);
            var factura = await consulta.Include(f => f.Items).FirstOrDefaultAsync();
            return factura == null ? ServiceResult<Factura>.Error("No tiene acceso a esta factura o no existe.")
                : ServiceResult<Factura>.Ok(factura);
        }

        public async Task<ServiceResult<Factura>> EmitirAsync(int ordenTrabajoId, int usuarioId,
            TipoDescuento tipoDescuento = TipoDescuento.SinDescuento, decimal descuentoValor = 0m)
        {
            if (await UsuarioAsync(usuarioId, "FACTURA_CREAR") == null)
                return ServiceResult<Factura>.Error("No tiene permiso para emitir facturas.");
            // El tipo llega por binding desde un desplegable: un valor fuera del enum no lo
            // rechaza nadie y la fabrica de estrategias lo contesta con NotImplementedException,
            // es decir un 500 en vez de un mensaje.
            if (!Enum.IsDefined(tipoDescuento))
                return ServiceResult<Factura>.Error("Seleccione un tipo de descuento válido.");
            var descuento = DescuentoNormalizado(tipoDescuento, descuentoValor);
            if (descuento == null)
                return ServiceResult<Factura>.Error(tipoDescuento == TipoDescuento.Porcentual
                    ? "El porcentaje de descuento debe ser mayor a cero, hasta 100 y con hasta dos decimales."
                    : "El descuento debe ser mayor a cero y tener hasta dos decimales.");
            await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                var orden = await _context.OrdenesTrabajo.FromSqlInterpolated(
                    $"SELECT * FROM [OrdenesTrabajo] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {ordenTrabajoId}")
                    .FirstOrDefaultAsync();
                if (orden == null) return ServiceResult<Factura>.Error("Orden no encontrada.");
                await _context.Entry(orden).ReloadAsync();
                if (!orden.Estado.AdmiteFacturacion)
                    return ServiceResult<Factura>.Error("La orden debe estar finalizada o rechazada.");
                if (await _context.Facturas.AnyAsync(f => f.OrdenTrabajoId == orden.Id))
                    return ServiceResult<Factura>.Error("La orden ya tiene una factura.");
                var factura = new Factura
                {
                    OrdenTrabajoId = orden.Id, FechaEmision = DateTime.Now,
                    Estado = EstadoFactura.Emitida,
                    NumeroFactura = $"FAC-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"
                };
                var cierre = await _context.CierresOrden.AsNoTracking()
                    .Include(c => c.Items).ThenInclude(i => i.PresupuestoVersionItem)
                    .Include(c => c.Materiales).ThenInclude(m => m.Repuesto)
                    .FirstOrDefaultAsync(c => c.OrdenTrabajoId == orden.Id);
                if (cierre != null)
                {
                    // Cierre sin reparación o reparación cancelada: se cobra sólo lo declarado en el registro de cierre.
                    var vigente = await _context.PresupuestoVersiones.AsNoTracking().Include(v => v.Items)
                        .Where(v => v.Presupuesto.OrdenTrabajoId == orden.Id && v.Decision == EstadoPresupuestoVersion.Aprobado)
                        .OrderByDescending(v => v.NumeroVersion).FirstOrDefaultAsync();
                    // El diagnóstico se factura una sola vez: si el presupuesto aprobado ya lo incluye como trabajo realizado, no se repite.
                    var diagnosticoYaFacturado = cierre.Items.Any(i => i.CantidadRealizada > 0 &&
                        string.Equals(i.PresupuestoVersionItem.Descripcion?.Trim(), DescripcionDiagnostico, StringComparison.OrdinalIgnoreCase));
                    if (!diagnosticoYaFacturado && await DiagnosticoCobrableAsync(orden))
                        factura.Items.Add(ItemDiagnostico(orden.CostoDiagnostico!.Value));
                    foreach (var trabajo in cierre.Items.Where(i => i.CantidadRealizada > 0).OrderBy(i => i.PresupuestoVersionItemId))
                        factura.Items.Add(new FacturaItem
                        {
                            Descripcion = trabajo.PresupuestoVersionItem.Descripcion, Cantidad = trabajo.CantidadRealizada,
                            PrecioUnitario = trabajo.PresupuestoVersionItem.PrecioUnitario
                        });
                    // Imputación determinista: el material utilizado de cada repuesto se asigna a las líneas aprobadas de ese
                    // repuesto por Id ascendente (orden de carga del presupuesto: primero las líneas más antiguas y luego las
                    // incorporadas por ampliaciones), hasta la cantidad de cada línea y a su precio unitario aprobado.
                    // Lo utilizado que exceda lo autorizado es una inconsistencia: no se factura.
                    foreach (var material in cierre.Materiales.Where(m => m.CantidadUtilizada > 0).OrderBy(m => m.RepuestoId))
                    {
                        var pendiente = material.CantidadUtilizada;
                        foreach (var linea in (vigente?.Items ?? []).Where(i => i.RepuestoId == material.RepuestoId).OrderBy(i => i.Id))
                        {
                            if (pendiente <= 0) break;
                            var cantidad = Math.Min(pendiente, linea.Cantidad);
                            if (cantidad <= 0) continue;
                            factura.Items.Add(new FacturaItem { Descripcion = linea.Descripcion, Cantidad = cantidad, PrecioUnitario = linea.PrecioUnitario });
                            pendiente -= cantidad;
                        }
                        if (pendiente > 0)
                            return ServiceResult<Factura>.Error($"El cierre declara material utilizado ({material.Repuesto.Nombre}) que supera lo autorizado en el presupuesto aprobado. No se factura material no autorizado.");
                    }
                    factura.Total = factura.Items.Sum(i => i.Cantidad * i.PrecioUnitario);
                    if (factura.Total < 0 || factura.Total > ImporteMaximo)
                        return ServiceResult<Factura>.Error("El total del cierre excede el importe admitido.");
                    factura.Observaciones = factura.Items.Count == 0
                        ? $"Cierre de la orden ({cierre.Resultado}): sin conceptos a cobrar."
                        : $"Cierre de la orden ({cierre.Resultado}): sólo diagnóstico, trabajos realizados y material utilizado.";
                }
                else if (orden.EstadoActual == EstadoOrden.Rechazado)
                {
                    // Presupuesto inicial rechazado: no se factura material no verificado. Primero debe cerrarse
                    // administrativamente la orden declarando el material utilizado y el devuelto.
                    return ServiceResult<Factura>.Error("La orden tiene el presupuesto rechazado: ciérrela (declarando materiales utilizados y devueltos) antes de facturar.");
                }
                else
                {
                    var presupuesto = await _context.Presupuestos.AsNoTracking()
                        .FirstOrDefaultAsync(p => p.OrdenTrabajoId == orden.Id);
                    if (presupuesto == null)
                        return ServiceResult<Factura>.Error("La orden no tiene presupuesto.");
                    // Alcance vigente: la última versión aprobada. Una ampliación rechazada no lo reemplaza ni lo invalida.
                    var version = await _context.PresupuestoVersiones.AsNoTracking().Include(v => v.Items)
                        .Where(v => v.PresupuestoId == presupuesto.Id && v.Decision == EstadoPresupuestoVersion.Aprobado)
                        .OrderByDescending(v => v.NumeroVersion).FirstOrDefaultAsync();
                    if (version == null)
                        return ServiceResult<Factura>.Error("La orden no tiene una versión aprobada del presupuesto.");
                    if (await _context.PresupuestoVersiones.AnyAsync(v => v.PresupuestoId == presupuesto.Id &&
                            v.NumeroVersion > version.NumeroVersion && v.Decision == EstadoPresupuestoVersion.Pendiente))
                        return ServiceResult<Factura>.Error("Hay una ampliación pendiente de decisión: resuélvala antes de facturar.");
                    // Un trabajo cubierto por garantía puede no dejar nada a cobrar; sin garantía, el total debe ser positivo.
                    var enGarantia = await _context.IngresosVehiculo.AnyAsync(i => i.Id == orden.IngresoVehiculoId && i.GarantiaAplicadaId != null);
                    if (!(ImporteValido(version.Total) || enGarantia && version.Total == 0m) || version.Items.Count == 0 ||
                        version.Items.Any(i => i.Cantidad <= 0 || i.PrecioUnitario < 0 ||
                            string.IsNullOrWhiteSpace(i.Descripcion)) ||
                        version.Items.Sum(i => i.Subtotal) != version.Total)
                        return ServiceResult<Factura>.Error("La versión aprobada tiene importes o conceptos inconsistentes.");
                    factura.Total = version.Total;
                    factura.PresupuestoOrigenId = presupuesto.Id;
                    factura.PresupuestoVersionOrigenId = version.Id;
                    factura.Observaciones = $"Reparación según presupuesto versión {version.NumeroVersion}.";
                    factura.Items = version.Items.Select(i => new FacturaItem
                    {
                        Descripcion = i.Descripcion, Cantidad = i.Cantidad, PrecioUnitario = i.PrecioUnitario
                    }).ToList();
                }
                // Patrón Strategy: el descuento lo resuelve la estrategia elegida.
                factura.Subtotal = factura.Total;
                // La estrategia fija acota el descuento al subtotal, asi que un valor mayor
                // igual produce una factura valida -- pero deja guardado un DescuentoValor que
                // no explica el MontoDescuento aplicado. Para que el comprobante se pueda
                // reconstruir desde lo que quedo escrito, se rechaza en vez de recortarse.
                if (tipoDescuento == TipoDescuento.Fijo && descuento.Value > factura.Subtotal)
                    return ServiceResult<Factura>.Error(
                        $"El descuento fijo ({descuento.Value:N2}) supera el subtotal de la factura " +
                        $"({factura.Subtotal:N2}). Use un descuento del 100 % para no cobrar nada.");
                factura.TipoDescuento = tipoDescuento;
                // El MISMO valor normalizado calcula y se guarda.
                factura.DescuentoValor = descuento.Value;
                factura.MontoDescuento = DescuentoStrategyFactory.Crear(tipoDescuento)
                    .CalcularDescuento(factura.Subtotal, descuento.Value);
                factura.Total = factura.Subtotal - factura.MontoDescuento;
                factura.Estado = EstadoInicial(factura.Total);

                _context.Facturas.Add(factura);
                await _context.SaveChangesAsync();
                await _notificaciones.ClienteAsync(orden.Id, "Factura emitida", TipoRecursoNotificacion.FacturaPropia, factura.Id);
                _auditoria.RegistrarOperacion("FACTURA_EMITIDA", "Factura", factura.Id, usuarioId, ResumenEconomico(factura));
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult<Factura>.Ok(factura, factura.Total <= 0m
                    ? "Factura emitida sin saldo a cobrar: queda saldada."
                    : "Factura emitida. Puede registrar el pago.");
            }
            catch (Exception ex) when (Conflicto(ex))
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Factura>.Error("La orden fue modificada o ya se emitió la factura. Actualice la pantalla.");
            }
            catch
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                throw;
            }
        }

        public async Task<ServiceResult<Factura>> RegistrarPagoAsync(int facturaId, decimal monto,
            MetodoPago metodoPago, int usuarioId, decimal saldoEsperado, decimal pagaCon = 0m)
        {
            if (await UsuarioAsync(usuarioId, "PAGO_REGISTRAR") == null)
                return ServiceResult<Factura>.Error("No tiene permiso para registrar pagos.");
            if (!Enum.IsDefined(metodoPago)) return ServiceResult<Factura>.Error("Método de pago inválido.");
            if (!ImporteValido(monto)) return ServiceResult<Factura>.Error("Ingrese un monto positivo con hasta dos decimales.");
            // "Paga con" solo se comparaba contra el monto: ni rango ni precision. Un importe
            // con mas de dos decimales se guarda redondeado por la columna decimal(18,2) --
            // el vuelto deja de ser el calculado -- y uno fuera de rango no da un mensaje,
            // da un desborde aritmetico de SQL Server, que llega como 500.
            if (!ImporteDeCaja(pagaCon))
                return ServiceResult<Factura>.Error("El importe con el que abona no puede ser negativo y admite hasta dos decimales.");
            var ordenId = await _context.Facturas.Where(f => f.Id == facturaId)
                .Select(f => (int?)f.OrdenTrabajoId).FirstOrDefaultAsync();
            if (!ordenId.HasValue) return ServiceResult<Factura>.Error("Factura no encontrada.");
            await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                // Mismo orden de bloqueo que emisión/Presupuesto; la factura queda bloqueada
                // hasta confirmar el pago, impidiendo sobrepagos concurrentes.
                var orden = await _context.OrdenesTrabajo.FromSqlInterpolated(
                    $"SELECT * FROM [OrdenesTrabajo] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {ordenId.Value}")
                    .FirstAsync();
                var factura = await _context.Facturas.FromSqlInterpolated(
                    $"SELECT * FROM [Facturas] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {facturaId}")
                    .FirstOrDefaultAsync();
                if (factura == null) return ServiceResult<Factura>.Error("La factura fue anulada. No admite pagos.");
                await _context.Entry(factura).ReloadAsync();
                if (!Enum.IsDefined(factura.Estado))
                    return ServiceResult<Factura>.Error("La factura tiene un estado no admitido. Debe revisarse antes de registrar pagos.");
                var pagado = await _context.Pagos.Where(p => p.FacturaId == facturaId && p.Estado == EstadoPago.Pagado)
                    .SumAsync(p => (decimal?)p.Monto) ?? 0;
                var saldo = factura.Total - pagado;
                if (saldo <= 0 || factura.Estado == EstadoFactura.Pagada)
                    return ServiceResult<Factura>.Error("La factura ya está pagada.");
                if (saldoEsperado != saldo)
                    return ServiceResult<Factura>.Error("El saldo cambió. Revise los pagos antes de volver a registrar.");
                if (monto > saldo) return ServiceResult<Factura>.Error("El monto supera el saldo pendiente.");
                var abona = ImporteAbonado(metodoPago, monto, pagaCon);
                if (!AdmiteVuelto(metodoPago) && pagaCon > monto)
                    return ServiceResult<Factura>.Error(
                        "Sólo en efectivo se registra un importe mayor al monto: no hay vuelto por tarjeta ni transferencia.");
                if (abona < monto)
                    return ServiceResult<Factura>.Error("El importe con el que abona es menor al monto a pagar.");

                var pago = new Pago
                {
                    FacturaId = factura.Id, Monto = monto, MetodoPago = metodoPago,
                    PagaCon = abona, Cambio = abona - monto,
                    FechaPago = DateTime.Now, Estado = EstadoPago.Pendiente,
                    RegistradoPorUsuarioId = usuarioId
                };
                // Proyecto académico: las estrategias no procesan cobros externos.
                await PagoStrategyFactory.Crear(metodoPago).Procesar(pago);
                if (pago.Estado != EstadoPago.Pagado)
                    return ServiceResult<Factura>.Error("El pago no fue confirmado.");
                _context.Pagos.Add(pago);
                factura.Estado = pagado + monto >= factura.Total ? EstadoFactura.Pagada : EstadoFactura.Emitida;
                await _context.SaveChangesAsync();
                await _notificaciones.ClienteAsync(orden.Id, "Pago registrado", TipoRecursoNotificacion.FacturaPropia, factura.Id);
                _auditoria.RegistrarOperacion("PAGO_REGISTRADO", "Pago", pago.Id, usuarioId, $"Orden #{orden.Id}; factura #{factura.Id}.");
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult<Factura>.Ok(factura,
                    factura.Estado == EstadoFactura.Pagada ? "Pago registrado. Factura pagada." : "Pago parcial registrado.");
            }
            catch (Exception ex) when (Conflicto(ex))
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Factura>.Error("Otro usuario actualizó la factura. Revise el saldo y el historial antes de reintentar.");
            }
            catch
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                throw;
            }
        }

        // El diagnóstico se cobra una sola vez y sólo si se realizó (hay contenido) y tiene un costo establecido.
        private async Task<bool> DiagnosticoCobrableAsync(OrdenTrabajo orden) =>
            orden.CostoDiagnostico.HasValue && ImporteValido(orden.CostoDiagnostico.Value) &&
            await _context.Diagnosticos.AsNoTracking().AnyAsync(d => d.OrdenTrabajoId == orden.Id && d.DescripcionActual != null && d.DescripcionActual != "");

        private const string DescripcionDiagnostico = "Diagnóstico/revisión del vehículo";

        private static FacturaItem ItemDiagnostico(decimal costo) => new()
        {
            Descripcion = DescripcionDiagnostico, Cantidad = 1, PrecioUnitario = costo
        };

        // El contexto oculta las facturas anuladas (no cuentan para la orden, los saldos ni los reportes); sólo se piden para consultarlas.
        private IQueryable<Factura> Consulta(bool incluirAnuladas = false) =>
            (incluirAnuladas ? _context.Facturas.IgnoreQueryFilters() : _context.Facturas).AsNoTracking()
            .Include(f => f.OrdenTrabajo).ThenInclude(o => o.IngresoVehiculo).ThenInclude(i => i.Turno).ThenInclude(t => t.Cliente)
            .Include(f => f.OrdenTrabajo).ThenInclude(o => o.IngresoVehiculo!).ThenInclude(i => i.Vehiculo).ThenInclude(v => v!.Marca)
            .Include(f => f.OrdenTrabajo).ThenInclude(o => o.IngresoVehiculo!).ThenInclude(i => i.Vehiculo).ThenInclude(v => v!.Modelo);

        private async Task<Usuario?> UsuarioAsync(int id, string patente)
        {
            if (!await _permisos.TienePermisoAsync(id, patente)) return null;
            return await _context.Usuarios.AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == id && u.Activo && u.Persona.Activo);
        }

        /// Una factura sin saldo a cobrar nace saldada: si quedara "Emitida" no habria forma
        /// de saldarla (un pago de 0 se rechaza) y la entrega del vehiculo, que exige la
        /// factura pagada, quedaria trabada para siempre.
        private static EstadoFactura EstadoInicial(decimal total) =>
            total <= 0m ? EstadoFactura.Pagada : EstadoFactura.Emitida;

        /// El vuelto existe solo en efectivo: con tarjeta o transferencia se debita el importe
        /// exacto, asi que un "abona con" mayor al monto es un error de carga.
        private static bool AdmiteVuelto(MetodoPago metodo) => metodo == MetodoPago.Efectivo;

        /// Importe que entrega quien paga: solo en efectivo puede ser mayor al monto.
        private static decimal ImporteAbonado(MetodoPago metodo, decimal monto, decimal pagaCon) =>
            AdmiteVuelto(metodo) && pagaCon > 0m ? pagaCon : monto;

        /// Tope de las columnas de importe: decimal(18,2). Lo que no entra ahi no lo rechaza
        /// la base con un mensaje util: lo rechaza con un desborde aritmetico.
        private const decimal ImporteMaximo = 9999999999999999.99m;

        private static bool DosDecimales(decimal valor) => decimal.Round(valor, 2) == valor;

        private static bool ImporteValido(decimal monto) =>
            monto > 0 && monto <= ImporteMaximo && DosDecimales(monto);

        /// Importe que entrega quien paga: cero (no se declaro) o positivo, dentro de la columna.
        private static bool ImporteDeCaja(decimal monto) =>
            monto >= 0 && monto <= ImporteMaximo && DosDecimales(monto);

        /// Valor de descuento que se usa para calcular Y para guardar; null si no es valido.
        /// "Sin descuento" normaliza a cero: lo que queda guardado es lo que se aplico, no lo
        /// que haya quedado escrito en un campo que la seleccion volvio irrelevante.
        private static decimal? DescuentoNormalizado(TipoDescuento tipo, decimal valor) => tipo switch
        {
            TipoDescuento.SinDescuento => 0m,
            TipoDescuento.Porcentual => valor > 0m && valor <= 100m && DosDecimales(valor) ? valor : null,
            TipoDescuento.Fijo => valor > 0m && valor <= ImporteMaximo && DosDecimales(valor) ? valor : null,
            _ => null
        };

        private static bool Conflicto(Exception ex) =>
            ex is SqlException sql && sql.Number is 1205 or 1222 or 2601 or 2627 ||
            ex.InnerException != null && Conflicto(ex.InnerException);
        internal static string ResumenEconomico(Factura factura) => FormattableString.Invariant(
            $"Factura #{factura.Id}; subtotal: {factura.Subtotal:0.00}; descuento {factura.TipoDescuento}: {factura.DescuentoValor:0.00}; descontado: {factura.MontoDescuento:0.00}; total: {factura.Total:0.00}.");
    }
}
