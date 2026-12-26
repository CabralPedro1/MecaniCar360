using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services
{
    public class TurnoService
    {
        private readonly MecaniCarContext _context;
        private readonly NotificacionService _notificaciones;
        private readonly AuditoriaService _auditoria;
        private readonly AgendaService _agendaService;
        private readonly PermisoService _permisoService;
        private readonly DominioVehicularService _dominioVehicularService;
        private readonly AvisosClienteService? _avisos;

        public TurnoService(
            MecaniCarContext context,
            AgendaService agendaService,
            PermisoService permisoService,
            DominioVehicularService dominioVehicularService, AuditoriaService auditoria, NotificacionService notificaciones,
            AvisosClienteService? avisos = null)
        {
            _avisos = avisos;
            _context = context;
            _notificaciones = notificaciones;
            _auditoria = auditoria;
            _agendaService = agendaService;
            _permisoService = permisoService;
            _dominioVehicularService = dominioVehicularService;
        }


        // =====================================
        // CONSULTAS
        // =====================================

        // Solo componen el grafo: filtros, orden y ejecucion permanecen en cada operacion.
        // Conservan el tracking configurado en el contexto y no abren consultas adicionales.
        private IQueryable<Turno> ConsultarConVehiculo() =>
            _context.Turnos
                .Include(t => t.Vehiculo).ThenInclude(v => v!.Marca)
                .Include(t => t.Vehiculo).ThenInclude(v => v!.Modelo);

        private IQueryable<Turno> ConsultarConDetalle() =>
            ConsultarConVehiculo()
                .Include(t => t.Cliente)
                .Include(t => t.IngresoVehiculo).ThenInclude(i => i!.OrdenTrabajo);

        public async Task<ServiceResult<List<Turno>>> ObtenerTodosAsync(
            int usuarioSolicitanteId)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioSolicitanteId,
                "TURNO_VER"))
            {
                return ServiceResult<List<Turno>>.Error(
                    "No posee permisos para consultar turnos.");
            }

            await _agendaService.ActualizarAusenciasAsync();
            var turnos = await ConsultarConDetalle()
                .OrderBy(t => t.FechaInicio)
                .ToListAsync();

            return ServiceResult<List<Turno>>.Ok(turnos);
        }


        public async Task<ServiceResult<Turno>> ObtenerPorIdAsync(
            int id,
            int usuarioSolicitanteId)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioSolicitanteId,
                "TURNO_VER"))
            {
                return ServiceResult<Turno>.Error(
                    "No posee permisos para consultar turnos.");
            }

            await _agendaService.ActualizarAusenciasAsync();
            return await ObtenerPorIdInternoAsync(id);
        }

        private async Task<ServiceResult<Turno>> ObtenerPorIdInternoAsync(
            int id)
        {
            var turno = await ConsultarConDetalle()
                .FirstOrDefaultAsync(t => t.Id == id);

            if (turno == null)
            {
                return ServiceResult<Turno>.Error(
                    "Turno no encontrado.");
            }

            return ServiceResult<Turno>.Ok(turno);
        }


        public async Task<ServiceResult<List<Turno>>> ObtenerTurnosPropiosAsync(
            int usuarioId, DateTime? proximosDesde = null)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioId,
                "CLIENTE_TURNO_VER"))
            {
                return ServiceResult<List<Turno>>.Error(
                    "No posee permisos para consultar sus turnos.");
            }

            var personaId = await _permisoService.ObtenerPersonaActivaIdAsync(usuarioId);

            if (!personaId.HasValue)
            {
                return ServiceResult<List<Turno>>.Error(
                    "Usuario no encontrado o inactivo.");
            }

            return ServiceResult<List<Turno>>.Ok(
                await ObtenerTurnosDePersonaInternoAsync(personaId.Value, proximosDesde));
        }

        public async Task<ServiceResult<Turno>> ObtenerTurnoPropioAsync(
            int usuarioId,
            int turnoId)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioId,
                "CLIENTE_TURNO_VER"))
            {
                return ServiceResult<Turno>.Error(
                    "No posee permisos para consultar sus turnos.");
            }

            var personaId = await _permisoService.ObtenerPersonaActivaIdAsync(usuarioId);

            if (!personaId.HasValue)
            {
                return ServiceResult<Turno>.Error(
                    "Usuario no encontrado o inactivo.");
            }

            var turno = await ObtenerTurnoPropioInternoAsync(
                personaId.Value,
                turnoId);

            return turno == null
                ? ServiceResult<Turno>.Error("Turno no encontrado.")
                : ServiceResult<Turno>.Ok(turno);
        }

        private async Task<List<Turno>> ObtenerTurnosDePersonaInternoAsync(
            int personaId, DateTime? proximosDesde)
        {
            await _agendaService.ActualizarAusenciasAsync();
            var propios = ConsultarConVehiculo().Where(t => t.ClienteId == personaId);
            return proximosDesde is DateTime desde
                ? await ProximosDelPortal(propios, desde).ToListAsync()
                : await propios.OrderByDescending(t => t.FechaInicio).ToListAsync();
        }

        private static IQueryable<Turno> ProximosDelPortal(IQueryable<Turno> propios, DateTime desde) =>
            propios.Where(t => t.Estado == EstadoTurno.Confirmado && t.FechaInicio >= desde)
                .OrderBy(t => t.FechaInicio).ThenBy(t => t.Id).Take(3);

        private async Task<Turno?> ObtenerTurnoPropioInternoAsync(
            int personaId,
            int turnoId)
        {
            await _agendaService.ActualizarAusenciasAsync();
            return await ConsultarConDetalle()
                .FirstOrDefaultAsync(t =>
                    t.Id == turnoId &&
                    t.ClienteId == personaId);
        }


        public async Task<ServiceResult<List<Turno>>> ObtenerTurnosDeFechaAsync(
            DateTime fecha,
            int usuarioSolicitanteId)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioSolicitanteId,
                "TURNO_VER"))
            {
                return ServiceResult<List<Turno>>.Error(
                    "No posee permisos para consultar turnos.");
            }

            await _agendaService.ActualizarAusenciasAsync();
            var desde = fecha.Date;
            var hasta = desde.AddDays(1);

            var turnos = await _context.Turnos
                .Include(t => t.Vehiculo)
                .Include(t => t.Cliente)
                .Where(t =>
                    t.FechaInicio >= desde &&
                    t.FechaInicio < hasta)
                .OrderBy(t => t.FechaInicio)
                .ToListAsync();

            return ServiceResult<List<Turno>>.Ok(turnos);
        }


        // =====================================
        // CREAR TURNO
        // =====================================

        public async Task<ServiceResult> CrearAsync(
            int clienteId,
            int? vehiculoId,
            TipoTurno tipo,
            DateTime? fechaInicio,
            string motivo,
            int usuarioId,
            string? observaciones = null,
            bool atencionInmediata = false,
            int? servicioId = null)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioId,
                "TURNO_CREAR"))
            {
                return ServiceResult.Error(
                    "No posee permisos para crear turnos.");
            }

            // La atención inmediata es una operación interna: equivale a una recepción sin reserva previa y exige
            // también INGRESO_REGISTRAR. Se resuelve con la misma autorización efectiva que usa la recepción
            // (denegaciones individuales incluidas) y antes de consultar agenda, cupos o abrir transacciones.
            if (atencionInmediata && !await _permisoService.TienePermisoAsync(
                usuarioId,
                "INGRESO_REGISTRAR"))
            {
                return ServiceResult.Error(
                    "No posee permisos para registrar una atención inmediata.");
            }

            if (FaltaServicio(tipo, servicioId))
                return ServiceResult.Error("Seleccione el servicio del turno.");

            return await CrearInternoAsync(
                clienteId,
                vehiculoId,
                tipo,
                fechaInicio,
                motivo,
                usuarioId,
                observaciones,
                atencionInmediata,
                servicioId,
                versionVista: null); // el cliente acepta el precio en la recepción
        }

        /// Con cuánta anticipación puede ingresar el vehículo y cuánta demora se tolera, según la configuración vigente.
        public Task<ReglasLlegada> ReglasLlegadaAsync() => _agendaService.ReglasLlegadaAsync();

        /// Último día que admite reservas.
        public Task<DateTime> FechaMaximaReservaAsync() => _agendaService.FechaMaximaReservaAsync();

        /// Servicios que se ofrecen al reservar. Sin permiso propio: lo piden los formularios de alta, ya autorizados.
        public Task<List<Servicio>> ObtenerServiciosOfrecidosAsync() =>
            _context.Servicios.AsNoTracking().Where(s => s.Activo).OrderBy(s => s.Nombre).ToListAsync();

        /// Un turno de servicio siempre indica cuál, en el portal y en el mostrador. Lo que no está en el catálogo es diagnóstico.
        public static bool FaltaServicio(TipoTurno tipo, int? servicioId) =>
            tipo == TipoTurno.Servicio && !servicioId.HasValue;

        /// El cliente acepta lo que vio: si el nombre, la descripción o el precio cambiaron, debe confirmar de nuevo.
        /// Sin versión (alta en el mostrador) no hay aceptación que comparar: el cliente acepta en la recepción.
        public static string? CambioDesdeQueSeMostro(Servicio vigente, string? versionVista) =>
            versionVista == null || versionVista == vigente.VersionVisible() ? null
                : $"El servicio elegido cambió: ahora es «{vigente.Nombre}» a $ {vigente.Precio:N2}. Revíselo y vuelva a confirmar.";

        public async Task<ServiceResult> CrearPropioAsync(
            int usuarioId,
            int? vehiculoId,
            TipoTurno tipo,
            DateTime? fechaInicio,
            string motivo,
            string? observaciones = null,
            int? servicioId = null,
            string? versionVista = null)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioId,
                "CLIENTE_TURNO_CREAR"))
            {
                return ServiceResult.Error(
                    "No posee permisos para crear sus turnos.");
            }

            if (FaltaServicio(tipo, servicioId))
                return ServiceResult.Error("Seleccione el servicio que necesita.");

            // Reservar equivale a aceptar el precio: no se admite sin saber qué servicio vio el cliente.
            if (tipo == TipoTurno.Servicio && string.IsNullOrEmpty(versionVista))
                return ServiceResult.Error("Revise el servicio y su precio, y vuelva a confirmar.");

            var personaId = await _permisoService.ObtenerPersonaActivaIdAsync(usuarioId);

            if (!personaId.HasValue)
            {
                return ServiceResult.Error(
                    "Usuario no encontrado o inactivo.");
            }

            if (vehiculoId.HasValue && !await _dominioVehicularService.EsTitularActualAsync(
                personaId.Value,
                vehiculoId.Value))
            {
                return ServiceResult.Error(
                    "El cliente no es el titular actual del vehículo.");
            }

            return await CrearInternoAsync(
                personaId.Value,
                vehiculoId,
                tipo,
                fechaInicio,
                motivo,
                usuarioId,
                observaciones,
                atencionInmediata: false, // el cliente sólo reserva turnos programados
                servicioId,
                versionVista);
        }

        private async Task<ServiceResult> CrearInternoAsync(
            int clienteId,
            int? vehiculoId,
            TipoTurno tipo,
            DateTime? fechaInicio,
            string motivo,
            int usuarioId,
            string? observaciones,
            bool atencionInmediata,
            int? servicioId,
            string? versionVista)
        {
            // ---------------------------------
            // VALIDACIONES BÁSICAS
            // ---------------------------------

            if (string.IsNullOrWhiteSpace(motivo))
            {
                return ServiceResult.Error(
                    "Debe indicar el motivo del turno.");
            }

            if (!atencionInmediata && !fechaInicio.HasValue)
            {
                return ServiceResult.Error(
                    "Debe indicar una fecha para el turno programado.");
            }

            if (!atencionInmediata && !vehiculoId.HasValue)
                return ServiceResult.Error("Seleccione el vehículo previsto para el turno programado.");

            var fechaEfectiva = atencionInmediata ? DateTime.Now : fechaInicio!.Value;
            if (!atencionInmediata && fechaEfectiva <= DateTime.Now)
                return ServiceResult.Error("La fecha del turno debe ser futura.");

            var cliente = await _context.Personas
                .FirstOrDefaultAsync(p =>
                    p.Id == clienteId &&
                    p.Activo);

            if (cliente == null)
            {
                return ServiceResult.Error(
                    "El cliente no existe o está inactivo.");
            }

            if (vehiculoId.HasValue && !await _context.Vehiculos.AnyAsync(v =>
                    v.Id == vehiculoId.Value && v.Activo))
            {
                return ServiceResult.Error(
                    "El vehículo no existe o está inactivo.");
            }


            // ---------------------------------
            // VERIFICAR TITULARIDAD
            // ---------------------------------

            if (vehiculoId.HasValue && !await _dominioVehicularService
                .EsTitularActualAsync(clienteId, vehiculoId.Value))
            {
                return ServiceResult.Error(
                    "El cliente no es el titular actual del vehículo.");
            }


            // ---------------------------------
            // EVITAR TURNO DUPLICADO
            // ---------------------------------

            // El interceptor de integridad adquiere el mutex de escritura al iniciar
            // la transaccion. Validar duplicados y cupo despues de obtenerlo evita
            // confirmar reservas basadas en lecturas anteriores a otra alta.
            await using var transaction = await _context.Database.BeginTransactionAsync();

            await _agendaService.ActualizarAusenciasAsync();
            var tieneTurnoActivo = vehiculoId.HasValue && await _context.Turnos
                .AnyAsync(t =>
                    t.VehiculoId == vehiculoId.Value &&
                    t.Estado != EstadoTurno.Cancelado &&
                    t.Estado != EstadoTurno.ClienteAusente &&
                    t.Estado != EstadoTurno.Finalizado);

            if (tieneTurnoActivo)
            {
                return ServiceResult.Error(
                    "El vehículo ya posee un turno activo.");
            }


            // ---------------------------------
            // DISPONIBILIDAD
            // ---------------------------------

            var disponibilidad = atencionInmediata
                ? await _agendaService.ValidarAtencionInmediataAsync(fechaEfectiva)
                : await _agendaService.ValidarDisponibilidadAsync(fechaEfectiva);
            if (!disponibilidad.Exitoso) return disponibilidad;

            // El precio sale siempre del catálogo vigente, nunca del formulario.
            Servicio? servicio = null;
            if (tipo == TipoTurno.Servicio && servicioId.HasValue)
            {
                servicio = await _context.Servicios.AsNoTracking()
                    .FirstOrDefaultAsync(s => s.Id == servicioId.Value && s.Activo);
                if (servicio == null)
                    return ServiceResult.Error("El servicio elegido ya no está disponible. Seleccione otro.");
                if (CambioDesdeQueSeMostro(servicio, versionVista) is { } cambio)
                    return ServiceResult.Error(cambio);
            }


            // ---------------------------------
            // CREAR TURNO
            // ---------------------------------

            var turno = new Turno
            {
                ClienteId = clienteId,
                VehiculoId = vehiculoId,
                Tipo = tipo,
                Motivo = motivo.Trim(),
                ServicioId = servicio?.Id,
                ServicioNombre = servicio?.Nombre,
                ServicioPrecio = servicio?.Precio,
                ServicioAceptadoEl = servicio != null && versionVista != null ? DateTime.Now : null,
                FechaInicio = fechaEfectiva,
                Estado = EstadoTurno.Confirmado,
                FechaCreacion = DateTime.Now,
                CreadoPorUsuarioId = usuarioId,
                Observaciones =
                    string.IsNullOrWhiteSpace(observaciones)
                        ? null
                        : observaciones.Trim()
            };

            _context.Turnos.Add(turno);

            await _context.SaveChangesAsync();


            // ---------------------------------
            // HISTORIAL
            // ---------------------------------

            _context.TurnoEstados.Add(
                new TurnoEstadoHistorial
                {
                    TurnoId = turno.Id,
                    Estado = EstadoTurno.Confirmado,
                    FechaCambio = DateTime.Now,
                    UsuarioId = usuarioId,
                    Observaciones = "Turno creado."
                });

            _auditoria.RegistrarOperacion("TURNO_CREADO", "Turno", turno.Id, usuarioId);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return ServiceResult.Ok(
                "Turno creado correctamente.");
        }


        // =====================================
        // CANCELAR
        // =====================================

        public async Task<ServiceResult> CancelarAsync(
            int turnoId,
            int usuarioId,
            string? motivo = null)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioId,
                "TURNO_CANCELAR"))
            {
                return ServiceResult.Error(
                    "No posee permisos para cancelar turnos.");
            }

            var resultado = await CancelarInternoAsync(turnoId, usuarioId, motivo, avisarAlCliente: true);
            if (resultado.Exitoso && _avisos != null)
                resultado.Mensaje += AvisosClienteService.ParaElEmpleado(await _avisos.TurnoCanceladoAsync(turnoId));
            return resultado;
        }

        public async Task<ServiceResult> CancelarPropioAsync(
            int turnoId,
            int usuarioId,
            string? motivo = null)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioId,
                "CLIENTE_TURNO_CANCELAR"))
            {
                return ServiceResult.Error(
                    "No posee permisos para cancelar sus turnos.");
            }

            var personaId = await _permisoService.ObtenerPersonaActivaIdAsync(usuarioId);

            if (!personaId.HasValue)
            {
                return ServiceResult.Error(
                    "Usuario no encontrado o inactivo.");
            }

            var turno = await ObtenerTurnoPropioInternoAsync(
                personaId.Value,
                turnoId);

            if (turno == null)
            {
                return ServiceResult.Error("Turno no encontrado.");
            }

            return await CancelarInternoAsync(turnoId, usuarioId, motivo);
        }

        private async Task<ServiceResult> CancelarInternoAsync(
            int turnoId,
            int usuarioId,
            string? motivo,
            bool avisarAlCliente = false)
        {
            await using var tx = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            try
            {
                var turno = await _context.Turnos.FromSqlInterpolated(
                    $"SELECT * FROM [Turnos] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {turnoId}").FirstOrDefaultAsync();
                if (turno != null)
                {
                    await _context.Entry(turno).ReloadAsync();
                    await _context.Entry(turno).Reference(t => t.IngresoVehiculo).LoadAsync();
                }

                if (turno == null)
                {
                    return ServiceResult.Error(
                        "Turno no encontrado.");
                }

                if (turno.Estado == EstadoTurno.Cancelado)
                {
                    return ServiceResult.Error(
                        "El turno ya está cancelado.");
                }

                if (turno.Estado == EstadoTurno.Finalizado)
                {
                    return ServiceResult.Error(
                        "No se puede cancelar un turno finalizado.");
                }

                if (turno.Estado == EstadoTurno.ClienteAusente)
                {
                    return ServiceResult.Error(
                        "No se puede cancelar un turno marcado como cliente ausente.");
                }

                if (turno.IngresoVehiculo != null)
                {
                    return ServiceResult.Error(
                        "No se puede cancelar un turno cuyo vehículo ya ingresó al taller.");
                }

                turno.Estado = EstadoTurno.Cancelado;

                _context.TurnoEstados.Add(
                    new TurnoEstadoHistorial
                    {
                        TurnoId = turno.Id,
                        Estado = EstadoTurno.Cancelado,
                        FechaCambio = DateTime.Now,
                        UsuarioId = usuarioId,
                        Observaciones =
                            string.IsNullOrWhiteSpace(motivo)
                                ? "Turno cancelado."
                                : motivo.Trim()
                    });

                await _notificaciones.TurnoAsync(turno, turno.FechaInicio, false);
                if (avisarAlCliente) await _notificaciones.TurnoClienteAsync(turno, turno.FechaInicio, false);
                _auditoria.RegistrarOperacion("TURNO_CANCELADO", "Turno", turno.Id, usuarioId);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult.Ok(
                    "Turno cancelado correctamente.");
            }
            catch
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                throw;
            }
        }


        // =====================================
        // CLIENTE AUSENTE
        // =====================================

        public async Task<ServiceResult> MarcarClienteAusenteAsync(
            int turnoId,
            int usuarioId)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioId,
                "TURNO_MODIFICAR"))
            {
                return ServiceResult.Error(
                    "No posee permisos para modificar turnos.");
            }

            // El inicio adquiere el mutex DVH/DVV antes del bloqueo del turno.
            await using var tx = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var turno = await _context.Turnos.FromSqlInterpolated(
                $"SELECT * FROM [Turnos] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {turnoId}").FirstOrDefaultAsync();
            if (turno != null) await _context.Entry(turno).ReloadAsync();

            if (turno == null)
            {
                return ServiceResult.Error(
                    "Turno no encontrado.");
            }

            if (turno.Estado != EstadoTurno.Confirmado)
            {
                return ServiceResult.Error(
                    "El turno debe estar confirmado.");
            }

            if (turno.FechaInicio > DateTime.Now)
            {
                return ServiceResult.Error(
                    "No se puede marcar como ausente antes del horario del turno.");
            }

            if (await _context.IngresosVehiculo.AnyAsync(i => i.TurnoId == turno.Id))
                return ServiceResult.Error("El vehículo ya fue recepcionado.");
            turno.Estado = EstadoTurno.ClienteAusente;

            _context.TurnoEstados.Add(
                new TurnoEstadoHistorial
                {
                    TurnoId = turno.Id,
                    Estado = EstadoTurno.ClienteAusente,
                    FechaCambio = DateTime.Now,
                    UsuarioId = usuarioId,
                    Observaciones = "Cliente ausente."
                });

            _auditoria.RegistrarOperacion("CLIENTE_AUSENTE", "Turno", turno.Id, usuarioId);
            await _context.SaveChangesAsync();
            await tx.CommitAsync();

            return ServiceResult.Ok(
                "Cliente marcado como ausente.");
        }


        // =====================================
        // REPROGRAMAR
        // =====================================

        public async Task<ServiceResult> ReprogramarAsync(
            int turnoId,
            DateTime nuevaFechaInicio,
            int usuarioId)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioId,
                "TURNO_MODIFICAR"))
            {
                return ServiceResult.Error(
                    "No posee permisos para modificar turnos.");
            }

            var (resultado, aviso) = await ReprogramarInternoAsync(turnoId, nuevaFechaInicio, usuarioId);
            resultado.Mensaje += AvisosClienteService.ParaElEmpleado(aviso);
            return resultado;
        }

        /// El cliente cambia su propio turno. Equivale a cancelarlo y sacar otro, sin perder el lugar si no hay cupo:
        /// por eso exige los dos permisos y aplica las mismas validaciones de horario, cupo y anticipación.
        public async Task<ServiceResult> ReprogramarPropioAsync(int turnoId, DateTime nuevaFechaInicio, int usuarioId)
        {
            if (!await _permisoService.TienePermisoAsync(usuarioId, "CLIENTE_TURNO_CANCELAR") ||
                !await _permisoService.TienePermisoAsync(usuarioId, "CLIENTE_TURNO_CREAR"))
                return ServiceResult.Error("No posee permisos para reprogramar sus turnos.");
            var personaId = await _permisoService.ObtenerPersonaActivaIdAsync(usuarioId);
            if (!personaId.HasValue) return ServiceResult.Error("Usuario no encontrado o inactivo.");
            var turno = await ObtenerTurnoPropioInternoAsync(personaId.Value, turnoId);
            if (turno == null) return ServiceResult.Error("Turno no encontrado.");
            if (turno.FechaInicio == nuevaFechaInicio) return ServiceResult.Error("El turno ya está en ese horario. Elija otro.");

            var (resultado, aviso) = await ReprogramarInternoAsync(turnoId, nuevaFechaInicio, usuarioId);
            if (aviso == ResultadoAviso.Enviado) resultado.Mensaje += " Le enviamos la confirmación por correo.";
            return resultado;
        }

        private async Task<(ServiceResult Resultado, ResultadoAviso? Aviso)> ReprogramarInternoAsync(
            int turnoId, DateTime nuevaFechaInicio, int usuarioId)
        {
            DateTime? anterior = null;
            var resultado = await GuardarReprogramacionAsync(turnoId, nuevaFechaInicio, usuarioId, fecha => anterior = fecha);
            // El correo sale con la reprogramación ya confirmada y fuera de la transacción.
            if (!resultado.Exitoso || _avisos == null || anterior is not { } antes || antes == nuevaFechaInicio) return (resultado, null);
            return (resultado, await _avisos.TurnoReprogramadoAsync(turnoId, antes, await ReglasLlegadaAsync()));
        }

        private async Task<ServiceResult> GuardarReprogramacionAsync(
            int turnoId, DateTime nuevaFechaInicio, int usuarioId, Action<DateTime> alGuardar)
        {
            await using var tx = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            try
            {
                await _agendaService.ActualizarAusenciasAsync();
                var turno = await _context.Turnos.FromSqlInterpolated(
                    $"SELECT * FROM [Turnos] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {turnoId}").FirstOrDefaultAsync();
                if (turno != null)
                {
                    await _context.Entry(turno).ReloadAsync();
                    await _context.Entry(turno).Reference(t => t.IngresoVehiculo).LoadAsync();
                }

                if (turno == null)
                {
                    return ServiceResult.Error(
                        "Turno no encontrado.");
                }

                if (turno.Estado != EstadoTurno.Confirmado)
                {
                    return ServiceResult.Error(
                        "Solo se pueden reprogramar turnos confirmados.");
                }

                if (turno.IngresoVehiculo != null)
                {
                    return ServiceResult.Error(
                        "No se puede reprogramar un turno cuyo vehículo ya ingresó al taller.");
                }

                if (nuevaFechaInicio <= DateTime.Now)
                {
                    return ServiceResult.Error(
                        "La nueva fecha del turno debe ser futura.");
                }


                // ---------------------------------
                // VALIDAR NUEVO HORARIO
                // ---------------------------------

                if (turno.VehiculoId.HasValue && await _context.Turnos.AnyAsync(t => t.Id != turno.Id &&
                    t.VehiculoId == turno.VehiculoId && t.Estado == EstadoTurno.Confirmado))
                    return ServiceResult.Error("El vehículo ya posee un turno activo.");
                var disponibilidad =
                    await _agendaService.ValidarDisponibilidadAsync(
                        nuevaFechaInicio,
                        turno.Id);

                if (!disponibilidad.Exitoso)
                {
                    return disponibilidad;
                }


                // ---------------------------------
                // GUARDAR CAMBIO
                // ---------------------------------

                var fechaAnterior = turno.FechaInicio;

                turno.FechaInicio = nuevaFechaInicio;

                _context.TurnoEstados.Add(
                    new TurnoEstadoHistorial
                    {
                        TurnoId = turno.Id,
                        Estado = turno.Estado,
                        FechaCambio = DateTime.Now,
                        UsuarioId = usuarioId,
                        Observaciones =
                            $"Turno reprogramado de " +
                            $"{fechaAnterior:dd/MM/yyyy HH:mm} " +
                            $"a {nuevaFechaInicio:dd/MM/yyyy HH:mm}."
                    });

                await _notificaciones.TurnoAsync(turno, fechaAnterior, true);
                await _notificaciones.TurnoClienteAsync(turno, fechaAnterior, true);
                _auditoria.RegistrarOperacion("TURNO_REPROGRAMADO", "Turno", turno.Id, usuarioId);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                alGuardar(fechaAnterior);

                return ServiceResult.Ok(
                    "Turno reprogramado correctamente.");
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
