using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services
{
    public sealed record ReglasLlegada(int AnticipoMinutos, int ToleranciaMinutos)
    {
        /// Texto para quien reserva: qué pasa si llega antes o después de la hora.
        public string Aviso() =>
            (AnticipoMinutos > 0 ? $"Puede ingresar el vehículo desde {Minutos(AnticipoMinutos)} antes de la hora elegida. "
                : "Puede ingresar el vehículo desde la hora elegida. ") +
            (ToleranciaMinutos > 0 ? $"Lo esperamos hasta {Minutos(ToleranciaMinutos)} después: pasado ese tiempo pierde el turno y tendrá que solicitar otro."
                : "Si llega tarde pierde el turno y tendrá que solicitar otro.");

        private static string Minutos(int cantidad) => cantidad == 1 ? "1 minuto" : $"{cantidad} minutos";
    }

    public class AgendaService
    {
        private readonly MecaniCarContext _context;
        private readonly PermisoService _permisos;
        private readonly IConfiguration _configuration;

        public AgendaService(
            MecaniCarContext context,
            IConfiguration configuration, PermisoService permisos)
        {
            _context = context;
            _permisos = permisos;
            _configuration = configuration;
        }


        // =====================================
        // CONFIGURACIÓN
        // =====================================

        internal Task<int> ActualizarAusenciasAsync() => new RecepcionAgendaService(_context, _permisos).ActualizarAusenciasAsync();
        internal Task<(int Cupo, int Ocupados)> DiaAsync(DateTime fecha) => new RecepcionAgendaService(_context, _permisos).DiaAsync(fecha);
        internal async Task<DateTime> FechaMaximaReservaAsync() => RecepcionAgendaService.FechaMaxima(DateTime.Today,
            (await new RecepcionAgendaService(_context, _permisos).ConfiguracionAsync()).DiasMaximosReserva);
        internal async Task<ReglasLlegada> ReglasLlegadaAsync() => new(IngresoVehiculoService.MinutosAnticipo(_configuration),
            (await new RecepcionAgendaService(_context, _permisos).ConfiguracionAsync()).ToleranciaMinutos);
        internal Task<ServiceResult> ValidarAtencionInmediataAsync(DateTime fecha) => ValidarDisponibilidadAsync(fecha, null, true);

        // =====================================
        // TURNOS DEL PERÍODO
        // =====================================

        public async Task<ServiceResult<List<Turno>>>
            ObtenerTurnosDelPeriodoAsync(
                DateTime desde,
                DateTime hasta, int usuarioSolicitanteId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioSolicitanteId, "TURNO_VER")) return ServiceResult<List<Turno>>.Error("Acceso denegado.");

            if (desde >= hasta)
            {
                return ServiceResult<List<Turno>>.Error(
                    "La fecha de inicio debe ser anterior a la fecha de fin.");
            }

            await ActualizarAusenciasAsync();
            var turnos = await _context.Turnos
                .Include(t => t.Vehiculo)
                .Include(t => t.Cliente)
                .Where(t =>
                    t.FechaInicio >= desde &&
                    t.FechaInicio < hasta &&
                    t.Estado != EstadoTurno.Cancelado &&
                    t.Estado != EstadoTurno.ClienteAusente)
                .OrderBy(t => t.FechaInicio)
                .ToListAsync();

            return ServiceResult<List<Turno>>
                .Ok(turnos);
        }


        // =====================================
        // VALIDAR DISPONIBILIDAD
        // =====================================

        internal async Task<ServiceResult>
            ValidarDisponibilidadAsync(
                DateTime fechaInicio)
        {
            return await ValidarDisponibilidadAsync(
                fechaInicio,
                null);
        }


        internal async Task<ServiceResult>
            ValidarDisponibilidadAsync(
                DateTime fechaInicio,
                int turnoIdExcluir)
        {
            return await ValidarDisponibilidadAsync(
                fechaInicio,
                (int?)turnoIdExcluir);
        }


        private async Task<ServiceResult>
            ValidarDisponibilidadAsync(
                DateTime fechaInicio,
                int? turnoIdExcluir, bool inmediata = false)
        {
            // ---------------------------------
            // FECHA FUTURA
            // ---------------------------------

            if (!inmediata && fechaInicio <= DateTime.Now)
            {
                return ServiceResult.Error(
                    "El turno debe corresponder a una fecha futura.");
            }


            var lectura = HorarioRecepcion.Leer(_configuration);
            if (!lectura.Exitoso) return ServiceResult.Error(lectura.Mensaje);
            var horario = lectura.Data!;
            if (!horario.Admite(fechaInicio, inmediata))
                return ServiceResult.Error(inmediata
                    ? $"La atención inmediata debe ser entre las {horario.Primera:hh\\:mm} y las {horario.Limite:hh\\:mm}."
                    : $"Seleccione una recepción entre {horario.Primera:hh\\:mm} y {horario.Ultima:hh\\:mm}, cada {horario.Intervalo} minutos.");

            if (!inmediata)
            {
                var maxima = await FechaMaximaReservaAsync();
                if (fechaInicio.Date > maxima) return ServiceResult.Error(FueraDePlazo(maxima));
            }

            await ActualizarAusenciasAsync();
            var diario = await new RecepcionAgendaService(_context, _permisos).DiaAsync(fechaInicio, turnoIdExcluir);
            var mismoDia = turnoIdExcluir.HasValue && await _context.Turnos.AsNoTracking()
                .AnyAsync(t => t.Id == turnoIdExcluir.Value && t.FechaInicio >= fechaInicio.Date && t.FechaInicio < fechaInicio.Date.AddDays(1));
            if (!mismoDia && diario.Ocupados >= diario.Cupo)
                return ServiceResult.Error("No hay cupo de recepción para esa fecha.");
            var inicioFranja = horario.InicioFranja(fechaInicio);
            var finFranja = inicioFranja.AddMinutes(horario.Intervalo);
            var query =
                _context.Turnos
                    .Where(t =>
                        t.FechaInicio >= inicioFranja && t.FechaInicio < finFranja &&
                        t.Estado !=
                            EstadoTurno.Cancelado &&
                        t.Estado !=
                            EstadoTurno.ClienteAusente);

            if (turnoIdExcluir.HasValue)
            {
                query = query.Where(t =>
                    t.Id !=
                    turnoIdExcluir.Value);
            }

            var cantidadTurnos =
                await query.CountAsync();

            if (cantidadTurnos >=
                horario.Capacidad)
            {
                return ServiceResult.Error(
                    "No hay disponibilidad para ese horario.");
            }

            return ServiceResult.Ok(
                "Hay disponibilidad para ese horario.");
        }


        private static string FueraDePlazo(DateTime maxima) => $"Se puede reservar hasta el {maxima:dd/MM/yyyy}.";

        // =====================================
        // HORARIOS DISPONIBLES
        // =====================================


        public async Task<ServiceResult<List<HorarioDisponible>>> ObtenerDisponibilidadAsync(DateTime fecha, int usuarioSolicitanteId)
        {
            if (!await _permisos.TieneAlgunoAsync(usuarioSolicitanteId, "TURNO_VER", "TURNO_CREAR", "TURNO_MODIFICAR", "CLIENTE_TURNO_CREAR"))
                return ServiceResult<List<HorarioDisponible>>.Error("Acceso denegado.");
            if (fecha.Date == DateTime.MaxValue.Date) return ServiceResult<List<HorarioDisponible>>.Error("Fecha inválida.");
            var lectura = HorarioRecepcion.Leer(_configuration);
            if (!lectura.Exitoso) return ServiceResult<List<HorarioDisponible>>.Error(lectura.Mensaje);
            var horario = lectura.Data!;
            var maxima = await FechaMaximaReservaAsync();
            if (fecha.Date > maxima) return ServiceResult<List<HorarioDisponible>>.Ok(new(), FueraDePlazo(maxima));
            await ActualizarAusenciasAsync();
            var diario = await DiaAsync(fecha);
            var fechas = await RecepcionAgendaService.Reservas(_context.Turnos.AsNoTracking(), fecha)
                .Select(t => t.FechaInicio).ToListAsync();
            var disponibles = horario.Horarios(fecha).Where(h => h > DateTime.Now).Select(h =>
                new HorarioDisponible(h, horario.Restantes(fechas.Count(t => t >= h && t < h.AddMinutes(horario.Intervalo)),
                    diario.Cupo, diario.Ocupados))).Where(h => h.CuposRestantes > 0).ToList();
            return ServiceResult<List<HorarioDisponible>>.Ok(disponibles);
        }

        // =====================================
        // AGENDA DEL DÍA
        // =====================================

        public async Task<ServiceResult<List<Turno>>>
            ObtenerAgendaDelDiaAsync(
                DateTime fecha, int usuarioSolicitanteId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioSolicitanteId, "TURNO_VER")) return ServiceResult<List<Turno>>.Error("Acceso denegado.");

            var desde =
                fecha.Date;

            var hasta =
                desde.AddDays(1);

            return await
                ObtenerTurnosDelPeriodoAsync(
                    desde,
                    hasta, usuarioSolicitanteId);
        }
    }
}