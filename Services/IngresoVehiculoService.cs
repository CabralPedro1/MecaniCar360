using System.ComponentModel.DataAnnotations;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using MecaniCar360.Models.ViewModels;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MecaniCar360.Services
{
    public class IngresoVehiculoService
    {
        private readonly MecaniCarContext _context;
        private readonly AuditoriaService _auditoria;
        private readonly PermisoService _permisoService;
        private readonly int _minutosAnticipoIngreso;

        public IngresoVehiculoService(
            MecaniCarContext context,
            PermisoService permisoService, AuditoriaService auditoria, IConfiguration? configuracion = null)
        {
            _minutosAnticipoIngreso = MinutosAnticipo(configuracion);
            _context = context;
            _auditoria = auditoria;
            _permisoService = permisoService;
        }

        public const int MinutosAnticipoPredeterminado = 15;

        internal static int MinutosAnticipo(IConfiguration? configuracion) =>
            int.TryParse(configuracion?["ConfiguracionTaller:MinutosAnticipoIngreso"], out var minutos) && minutos >= 0
                ? minutos : MinutosAnticipoPredeterminado;

        /// El vehículo ingresa desde unos minutos antes del turno y sólo durante ese día. Devuelve el motivo del rechazo o null.
        /// La tolerancia de ausencia se aplica aparte: un turno vencido ya no está confirmado.
        public static string? FueraDeHorario(DateTime turno, DateTime ahora, int minutosAnticipo)
        {
            if (ahora.Date > turno.Date)
                return $"El turno era del {turno:dd/MM/yyyy}: ya no permite el ingreso. Reprográmelo o cargue uno nuevo.";
            return ahora < turno.AddMinutes(-minutosAnticipo)
                ? $"El turno es el {turno:dd/MM/yyyy} a las {turno:HH:mm}. El ingreso se habilita {minutosAnticipo} minutos antes."
                : null;
        }

        /// Un servicio con precio no ingresa al taller sin la aceptación del cliente, dada al reservar o en la recepción.
        public static bool FaltaAceptarServicio(Turno turno, bool aceptaEnRecepcion) =>
            turno.ServicioNombre != null && !turno.ServicioAceptadoEl.HasValue && !aceptaEnRecepcion;

        // =====================================
        // CONSULTAS
        // =====================================

        public async Task<ServiceResult<IngresoVehiculo>> ObtenerPorIdAsync(
            int id,
            int usuarioSolicitanteId)
        {
            if (!await TienePermisoAsync(
                    usuarioSolicitanteId,
                    "INGRESO_VER"))
            {
                return ServiceResult<IngresoVehiculo>.Error(
                    "No tiene permisos para consultar ingresos.");
            }

            var ingreso = await _context.IngresosVehiculo
                .Include(i => i.OrdenTrabajo)
                .Include(i => i.Vehiculo)
                    .ThenInclude(v => v.Marca)
                .Include(i => i.Vehiculo)
                    .ThenInclude(v => v.Modelo)
                .Include(i => i.Turno)
                    .ThenInclude(t => t.Cliente)


                .FirstOrDefaultAsync(i => i.Id == id);

            if (ingreso == null)
            {
                return ServiceResult<IngresoVehiculo>.Error(
                    "Ingreso de vehículo no encontrado.");
            }

            return ServiceResult<IngresoVehiculo>.Ok(
                ingreso);
        }


        public async Task<ServiceResult<IngresoVehiculo>> ObtenerPorTurnoAsync(
            int turnoId,
            int usuarioSolicitanteId)
        {
            if (!await TienePermisoAsync(
                    usuarioSolicitanteId,
                    "INGRESO_VER"))
            {
                return ServiceResult<IngresoVehiculo>.Error(
                    "No tiene permisos para consultar ingresos.");
            }

            var ingreso = await _context.IngresosVehiculo
                .Include(i => i.OrdenTrabajo)
                .Include(i => i.Vehiculo)
                    .ThenInclude(v => v.Marca)
                .Include(i => i.Vehiculo)
                    .ThenInclude(v => v.Modelo)
                .Include(i => i.Turno)
                    .ThenInclude(t => t.Cliente)

                .FirstOrDefaultAsync(i =>
                    i.TurnoId == turnoId);

            if (ingreso == null)
            {
                return ServiceResult<IngresoVehiculo>.Error(
                    "El vehículo todavía no posee un ingreso registrado.");
            }

            return ServiceResult<IngresoVehiculo>.Ok(
                ingreso);
        }


        public async Task<ServiceResult<RegistrarIngresoViewModel>> PrepararRegistroAsync(
            int turnoId,
            int usuarioSolicitanteId)
        {
            if (!await TienePermisoAsync(usuarioSolicitanteId, "INGRESO_REGISTRAR"))
                return ServiceResult<RegistrarIngresoViewModel>.Error("No tiene permisos para registrar ingresos.");

            await new RecepcionAgendaService(_context, _permisoService).ActualizarAusenciasAsync();
            var turno = await _context.Turnos.AsNoTracking()
                .Include(t => t.Cliente)
                .Include(t => t.Vehiculo)
                .Include(t => t.IngresoVehiculo)
                .FirstOrDefaultAsync(t => t.Id == turnoId);
            if (turno == null)
                return ServiceResult<RegistrarIngresoViewModel>.Error("Turno no encontrado.");

            var vehiculos = await VehiculosParaRegistro(turno.ClienteId).ToListAsync();

            return ServiceResult<RegistrarIngresoViewModel>.Ok(new RegistrarIngresoViewModel
            {
                TurnoId = turno.Id,
                Turno = turno,
                AvisoHorario = FueraDeHorario(turno.FechaInicio, DateTime.Now, _minutosAnticipoIngreso),
                Vehiculos = vehiculos,
                Garantias = await new CoberturaGarantia(_context).VigentesAsync(vehiculos.Select(v => v.Id).ToList(), DateTime.Now),
                VehiculoId = turno.VehiculoId.HasValue && vehiculos.Any(v => v.Id == turno.VehiculoId.Value)
                    ? turno.VehiculoId
                    : null,
                Kilometraje = turno.Vehiculo?.Kilometraje
            });
        }


        // La raiz debe seguir siendo una entidad para cargar Marca y Modelo.
        private IQueryable<Vehiculo> VehiculosParaRegistro(int clienteId) =>
            _context.Vehiculos.AsNoTracking()
                .Where(v => v.Activo && v.DominiosVehiculares.Any(d =>
                    d.PersonaId == clienteId && d.FechaHasta == null))
                .Include(v => v.Marca)
                .Include(v => v.Modelo)
                .OrderBy(v => v.Patente);

        // =====================================
        // REGISTRAR INGRESO + CREAR ORDEN
        // =====================================

        public async Task<ServiceResult<OrdenTrabajo>>
            RegistrarIngresoYCrearOrdenAsync(
                RegistrarIngresoViewModel model,
                int usuarioSolicitanteId)
        {
            if (!await TienePermisoAsync(
                    usuarioSolicitanteId,
                    "INGRESO_REGISTRAR"))
            {
                return ServiceResult<OrdenTrabajo>.Error(
                    "No tiene permisos para registrar ingresos.");
            }

            var validaciones = new List<ValidationResult>();
            if (!Validator.TryValidateObject(model, new ValidationContext(model), validaciones, validateAllProperties: true))
                return ServiceResult<OrdenTrabajo>.Error(validaciones.FirstOrDefault()?.ErrorMessage ?? "Revise los datos de recepción.");

            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            try
            {
                await new RecepcionAgendaService(_context, _permisoService).ActualizarAusenciasAsync();
                // =====================================
                // BUSCAR TURNO
                // =====================================

                var turno = await _context.Turnos
                    .FromSqlInterpolated($"SELECT * FROM [Turnos] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {model.TurnoId}")
                    .Include(t => t.Vehiculo)
                    .Include(t => t.IngresoVehiculo)
                    .Include(t => t.Cliente)
                    .FirstOrDefaultAsync(t =>
                        t.Id == model.TurnoId);

                // La consulta bloqueada puede devolver una instancia ya rastreada.
                // Refrescar sus valores persistidos antes de validar el estado.
                if (turno != null) await _context.Entry(turno).ReloadAsync();

                if (turno == null || _context.Entry(turno).State == EntityState.Detached)
                {
                    return ServiceResult<OrdenTrabajo>.Error(
                        "Turno no encontrado.");
                }


                // =====================================
                // VALIDAR ESTADO
                // =====================================

                if (turno.Estado == EstadoTurno.Cancelado)
                {
                    return ServiceResult<OrdenTrabajo>.Error(
                        "No se puede registrar el ingreso de un turno cancelado.");
                }

                if (turno.Estado == EstadoTurno.ClienteAusente)
                {
                    return ServiceResult<OrdenTrabajo>.Error(
                        "El cliente fue marcado como ausente.");
                }

                if (turno.Estado == EstadoTurno.Finalizado)
                {
                    return ServiceResult<OrdenTrabajo>.Error(
                        "El turno ya fue atendido.");
                }

                if (turno.Estado != EstadoTurno.Confirmado)
                {
                    return ServiceResult<OrdenTrabajo>.Error(
                        "Solo se puede registrar el ingreso de un turno confirmado.");
                }

                if (FueraDeHorario(turno.FechaInicio, DateTime.Now, _minutosAnticipoIngreso) is { } fueraDeHorario)
                    return ServiceResult<OrdenTrabajo>.Error(fueraDeHorario);


                // =====================================
                // EVITAR DOBLE INGRESO
                // =====================================

                if (turno.IngresoVehiculo != null)
                {
                    return ServiceResult<OrdenTrabajo>.Error(
                        "El vehículo ya posee un ingreso registrado.");
                }

                var faltantes = MecaniCar360.Helpers.DatosRecepcionCliente.Faltantes(turno.Cliente);
                var dniCliente = turno.Cliente.Dni;
                if (faltantes.Count > 0 || string.IsNullOrWhiteSpace(dniCliente))
                    return ServiceResult<OrdenTrabajo>.Error("Complete los datos del cliente antes de recibir el vehículo: " + string.Join(", ", faltantes));

                var vehiculo = await _context.Vehiculos
                    .FromSqlInterpolated($"SELECT * FROM [Vehiculos] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {model.VehiculoId!.Value}")
                    .Include(v => v.Marca)
                    .Include(v => v.Modelo)
                    .FirstOrDefaultAsync(v => v.Activo);
                if (vehiculo == null)
                    return ServiceResult<OrdenTrabajo>.Error("El vehículo seleccionado no existe o está inactivo.");

                var titularValido = await _context.DominiosVehiculares.AnyAsync(d =>
                    d.PersonaId == turno.ClienteId && d.VehiculoId == vehiculo.Id && d.FechaHasta == null);
                if (!titularValido)
                    return ServiceResult<OrdenTrabajo>.Error("El vehículo recibido no pertenece al cliente del turno.");

                if (await _context.IngresosVehiculo.AnyAsync(i => i.VehiculoId == vehiculo.Id && i.FechaEgreso == null))
                    return ServiceResult<OrdenTrabajo>.Error("El vehículo ya tiene un ingreso activo en el taller.");

                if (vehiculo.Kilometraje.HasValue && model.Kilometraje!.Value < vehiculo.Kilometraje.Value && !model.ConfirmarKilometrajeMenor)
                    return ServiceResult<OrdenTrabajo>.Error("Confirme expresamente el kilometraje menor al registrado anteriormente.");

                if (model.EstadoExterior == EstadoExteriorRecepcion.ConObservaciones && string.IsNullOrWhiteSpace(model.DescripcionEstadoExterior))
                    return ServiceResult<OrdenTrabajo>.Error("Describa el estado exterior del vehículo.");
                if (model.EstadoExterior == EstadoExteriorRecepcion.SinDanosVisiblesDeclarados && !string.IsNullOrWhiteSpace(model.DescripcionEstadoExterior))
                    return ServiceResult<OrdenTrabajo>.Error("Quite la descripción exterior o seleccione el estado con observaciones.");
                if (!model.VerificadoConCliente)
                    return ServiceResult<OrdenTrabajo>.Error("Debe verificar los datos de recepción con el cliente.");
                if (FaltaAceptarServicio(turno, model.AceptaPrecioServicio))
                    return ServiceResult<OrdenTrabajo>.Error("Para ingresar el vehículo, el cliente debe aceptar el precio del servicio. Si no lo acepta, cancele el turno.");

                GarantiaVigente? garantia = null;
                if (model.GarantiaId.HasValue)
                {
                    garantia = (await new CoberturaGarantia(_context).VigentesAsync([vehiculo.Id], DateTime.Now))
                        .FirstOrDefault(g => g.Id == model.GarantiaId.Value);
                    if (garantia == null)
                        return ServiceResult<OrdenTrabajo>.Error("La garantía elegida no está vigente o no corresponde al vehículo recibido.");
                }
                // El servicio pedido es justo lo que la garantía cubre: se atiende sin cargo.
                var servicioCubierto = garantia != null && CoberturaGarantia.Cubre(garantia, turno.ServicioNombre);

                var accesorios = model.AccesoriosSeleccionados.Aggregate(AccesoriosRecepcion.Ninguno, (actual, item) => actual | item);
                var otrosSeleccionado = accesorios.HasFlag(AccesoriosRecepcion.Otros);
                if (otrosSeleccionado != !string.IsNullOrWhiteSpace(model.OtrosAccesorios))
                    return ServiceResult<OrdenTrabajo>.Error("La descripción de Otros debe corresponder con la selección de accesorios.");


                // =====================================
                // CREAR INGRESO
                // =====================================

                var ingreso = new IngresoVehiculo
                {
                    TurnoId = turno.Id,
                    VehiculoId = vehiculo.Id,
                    RegistradoPorUsuarioId = usuarioSolicitanteId,
                    ClienteNombreSnapshot = $"{turno.Cliente.Nombre} {turno.Cliente.Apellido}".Trim(),
                    ClienteDniSnapshot = dniCliente.Trim(),
                    VehiculoPatenteSnapshot = vehiculo.Patente.Trim(),
                    VehiculoDescripcionSnapshot = MecaniCar360.Helpers.ReferenciaVehiculo.DescripcionRecepcion(vehiculo),
                    GarantiaAplicadaId = garantia?.Id,
                    Kilometraje = model.Kilometraje!.Value,
                    NivelCombustible = model.NivelCombustible!.Value,
                    EstadoExterior = model.EstadoExterior!.Value,
                    ObservacionesEstadoExterior = string.IsNullOrWhiteSpace(model.DescripcionEstadoExterior) ? null : model.DescripcionEstadoExterior.Trim(),
                    Accesorios = accesorios,
                    OtrosAccesorios = otrosSeleccionado ? model.OtrosAccesorios!.Trim() : null,
                    DatosVerificadosConCliente = true,

                    FechaIngreso =
                        DateTime.Now,

                    ClienteEspera =
                        turno.Tipo == TipoTurno.Servicio && model.ClienteEspera,

                    ObservacionesRecepcion =
                        string.IsNullOrWhiteSpace(model.ObservacionesRecepcion)
                            ? null
                            : model.ObservacionesRecepcion.Trim()
                };

                _context.IngresosVehiculo.Add(
                    ingreso);


                // =====================================
                // FINALIZAR TURNO
                // =====================================

                turno.Estado =
                    EstadoTurno.Finalizado;
                vehiculo.Kilometraje = model.Kilometraje.Value;
                var precioReservado = turno.ServicioPrecio;
                if (servicioCubierto) turno.ServicioPrecio = 0m;

                _context.TurnoEstados.Add(
                    new TurnoEstadoHistorial
                    {
                        TurnoId =
                            turno.Id,

                        Estado =
                            EstadoTurno.Finalizado,

                        FechaCambio =
                            DateTime.Now,

                        UsuarioId =
                            usuarioSolicitanteId,

                        Observaciones =
                            "Vehículo ingresado al taller."
                    });


                // =====================================
                // GUARDAR INGRESO
                // =====================================

                await _context.SaveChangesAsync();


                // =====================================
                // CREAR ORDEN DE TRABAJO
                // =====================================

                var orden = new OrdenTrabajo
                {
                    IngresoVehiculoId =
                        ingreso.Id,

                    EstadoActual =
                        EstadoOrden.Pendiente,

                    FechaInicio =
                        DateTime.Now,

                    CreadaPorUsuarioId =
                        usuarioSolicitanteId
                };

                _context.OrdenesTrabajo.Add(
                    orden);


                await _context.SaveChangesAsync();


                // =====================================
                // HISTORIAL DE LA ORDEN
                // =====================================

                _context.OrdenTrabajoEstados.Add(
                    new OrdenTrabajoEstadoHistorial
                    {
                        OrdenTrabajoId =
                            orden.Id,

                        Estado =
                            EstadoOrden.Pendiente,

                        Fecha =
                            DateTime.Now
                    });


                await _context.SaveChangesAsync();


                // =====================================
                // SERVICIO DE PRECIO YA ACEPTADO
                // =====================================

                var aceptadoAlReservar = turno.ServicioAceptadoEl.HasValue;
                if (!aceptadoAlReservar && turno.ServicioNombre != null)
                    turno.ServicioAceptadoEl = DateTime.Now;
                var presupuesto = PresupuestoService.AprobadoPorAceptacion(orden, turno, usuarioSolicitanteId, aceptadoAlReservar);
                if (presupuesto != null)
                {
                    _context.Presupuestos.Add(presupuesto);
                    await _context.SaveChangesAsync();
                    _auditoria.RegistrarOperacion("PRESUPUESTO_APROBADO", "PresupuestoVersion", presupuesto.Versiones.Single().Id, usuarioSolicitanteId,
                        $"Orden #{orden.Id}; servicio aceptado por el cliente {(aceptadoAlReservar ? "al reservar" : "en la recepción")}.");
                }


                // =====================================
                // CONFIRMAR TRANSACCIÓN
                // =====================================

                _auditoria.RegistrarOperacion("INGRESO_VEHICULO_ORDEN_CREADA", "OrdenTrabajo", orden.Id, usuarioSolicitanteId,
                    $"Ingreso #{ingreso.Id}; turno #{turno.Id} finalizado." + (garantia == null ? "" : $" Garantía #{garantia.Id} aplicada.") +
                    (servicioCubierto ? FormattableString.Invariant($" Servicio sin cargo; precio reservado: {precioReservado:0.00}.") : ""));
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();


                return ServiceResult<OrdenTrabajo>.Ok(
                    orden,
                    "Ingreso del vehículo y orden de trabajo registrados correctamente." +
                    (presupuesto == null ? "" : servicioCubierto ? " El servicio está cubierto por la garantía: no se cobra." : " El presupuesto del servicio quedó aprobado."));
            }
            catch (DbUpdateException ex)
                when (EsViolacionUnicidad(ex))
            {
                await RevertirSiActivaAsync(transaction, ex);

                return ServiceResult<OrdenTrabajo>.Error(
                    "No se pudo completar la recepción porque el turno, la orden o el vehículo ya tiene una asociación activa.");
            }
            catch (Exception ex)
            {
                await RevertirSiActivaAsync(transaction, ex);
                throw;
            }
        }


        // =====================================
        // VEHÍCULOS EN EL TALLER
        // =====================================

        public async Task<ServiceResult<List<IngresoVehiculo>>>
            ObtenerVehiculosEnTallerAsync(
                int usuarioSolicitanteId)
        {
            if (!await TienePermisoAsync(
                    usuarioSolicitanteId,
                    "INGRESO_VER"))
            {
                return ServiceResult<List<IngresoVehiculo>>.Error(
                    "No tiene permisos para consultar ingresos.");
            }

            var ingresos = await _context.IngresosVehiculo
                .Include(i => i.OrdenTrabajo)
                .Include(i => i.Vehiculo)
                    .ThenInclude(v => v.Marca)
                .Include(i => i.Vehiculo)
                    .ThenInclude(v => v.Modelo)
                .Include(i => i.Turno)
                    .ThenInclude(t => t.Cliente)

                .Where(i =>
                    !i.FechaEgreso.HasValue)

                .OrderBy(i =>
                    i.FechaIngreso)

                .ToListAsync();

            return ServiceResult<List<IngresoVehiculo>>.Ok(
                ingresos);
        }

        private static async Task RevertirSiActivaAsync(IDbContextTransaction transaction, Exception original)
        {
            // SqlClient desvincula la conexión cuando el coordinador ya completó el rollback.
            if (transaction.GetDbTransaction().Connection == null)
                return;

            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch (Exception rollback)
            {
                throw new AggregateException(
                    "Falló la operación de recepción y también su rollback.", original, rollback);
            }
        }

        private async Task<bool> TienePermisoAsync(
            int usuarioId,
            string patente)
        {
            return await _permisoService.TienePermisoAsync(
                usuarioId,
                patente);
        }

        private static bool EsViolacionUnicidad(
            DbUpdateException exception)
        {
            return exception.InnerException is SqlException sqlException &&
                (sqlException.Number == 2601 ||
                 sqlException.Number == 2627);
        }


    }
}
