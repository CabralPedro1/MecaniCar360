using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services;

public sealed class RecepcionAgendaService(MecaniCarContext db, PermisoService permisos,
    AuditoriaService? auditoria = null, TimeProvider? reloj = null)
{
    private readonly TimeProvider tiempo = reloj ?? TimeProvider.System;
    public static bool ConsumeCupo(EstadoTurno estado) => estado is
        EstadoTurno.Confirmado or EstadoTurno.Finalizado;
    public static bool Vencido(EstadoTurno estado, DateTime fecha, bool ingresado, DateTime ahora, int tolerancia) =>
        !ingresado && estado == EstadoTurno.Confirmado &&
        fecha <= ahora.AddMinutes(-tolerancia);
    internal static IQueryable<Turno> Reservas(IQueryable<Turno> turnos, DateTime fecha) =>
        turnos.Where(t => t.FechaInicio >= fecha.Date && t.FechaInicio < fecha.Date.AddDays(1) &&
            (t.Estado == EstadoTurno.Confirmado || t.Estado == EstadoTurno.Finalizado));
    public static DateTime FechaMaxima(DateTime hoy, int diasMaximos) => hoy.Date.AddDays(diasMaximos);
    internal Task<ConfiguracionRecepcion> ConfiguracionAsync() => db.ConfiguracionRecepcion.AsNoTracking().SingleAsync();
    private DateTime Ahora(ConfiguracionRecepcion config)
    {
        var zona = TimeZoneInfo.FindSystemTimeZoneById(config.ZonaHoraria);
        var utc = tiempo.GetUtcNow();
        if (TimeZoneInfo.Local.GetUtcOffset(utc) != zona.GetUtcOffset(utc))
            throw new InvalidOperationException("La zona horaria del servidor no coincide con la agenda. No se procesaron ausencias.");
        return TimeZoneInfo.ConvertTime(utc, zona).DateTime;
    }
    internal async Task<(int Cupo, int Ocupados)> DiaAsync(DateTime fecha, int? excluir = null)
    {
        var c = await ConfiguracionAsync();
        var cupo = await db.CuposRecepcionFecha.AsNoTracking().Where(x => x.Fecha == fecha.Date)
            .Select(x => (int?)x.Cupo).SingleOrDefaultAsync() ?? c.CupoDiario;
        var q = Reservas(db.Turnos.AsNoTracking(), fecha);
        if (excluir.HasValue) q = q.Where(t => t.Id != excluir.Value);
        return (cupo, await q.CountAsync());
    }
    // Sólo infraestructura interna: nunca un endpoint público de mutación.
    internal async Task<int> ActualizarAusenciasAsync(CancellationToken ct = default)
    {
        if (db.ChangeTracker.HasChanges()) throw new InvalidOperationException("La revisión de ausencias requiere un contexto sin cambios pendientes.");
        var propia = db.Database.CurrentTransaction == null;
        await using var tx = propia ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct) : null;
        try
        {
            var config = await ConfiguracionAsync();
            var ahora = Ahora(config);
            var limite = ahora.AddMinutes(-config.ToleranciaMinutos);
            var ids = await db.Turnos.AsNoTracking().Where(t =>
                t.Estado == EstadoTurno.Confirmado &&
                t.FechaInicio <= limite && t.IngresoVehiculo == null).OrderBy(t => t.Id).Select(t => t.Id).ToListAsync(ct);
            var cantidad = 0;
            foreach (var id in ids)
            {
                var turno = await db.Turnos.FromSqlInterpolated(
                    $"SELECT * FROM [Turnos] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {id}").SingleAsync(ct);
                await db.Entry(turno).ReloadAsync(ct);
                var ingresado = await db.IngresosVehiculo.AnyAsync(i => i.TurnoId == id, ct);
                if (!Vencido(turno.Estado, turno.FechaInicio, ingresado, ahora, config.ToleranciaMinutos)) continue;
                turno.Estado = EstadoTurno.ClienteAusente;
                db.TurnoEstados.Add(new TurnoEstadoHistorial { TurnoId = id, Estado = EstadoTurno.ClienteAusente,
                    FechaCambio = ahora, UsuarioId = null, Observaciones = "Ausencia automática por vencimiento de tolerancia." });
                db.Auditorias.Add(new Auditoria { Accion = "CLIENTE_AUSENTE_AUTOMATICO", FechaUtc = DateTime.UtcNow, Resultado = "Exito", Entidad = "Turno", EntidadId = id,
                    UsuarioId = null, Fecha = ahora, Descripcion = "Sistema: venció la tolerancia sin recepción." });
                cantidad++;
            }
            if (cantidad > 0) await db.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);
            return cantidad;
        }
        catch { if (tx != null) await tx.RollbackAsync(ct); db.ChangeTracker.Clear(); throw; }
    }
    public async Task<ServiceResult> GuardarAsync(int actor, int cupo, int tolerancia, DateTime? fecha = null, bool eliminar = false, int? diasMaximos = null, int? mesesSinVolver = null)
    {
        if (!await permisos.EsAdministradorAsync(actor) || !await permisos.TienePermisoAsync(actor, "TURNO_MODIFICAR"))
            return ServiceResult.Error("Acceso reservado a ADMIN.");
        if (cupo < 0 || tolerancia < 0 || tolerancia > 1440 || fecha?.Date == DateTime.MaxValue.Date)
            return ServiceResult.Error("Revise cupo y tolerancia (0 a 1440 minutos).");
        if (diasMaximos is < 1 or > 365) return ServiceResult.Error("La anticipación máxima debe estar entre 1 y 365 días.");
        if (mesesSinVolver is < 0 or > 24) return ServiceResult.Error("El recordatorio para volver debe estar entre 0 y 24 meses.");
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            if (!await permisos.EsAdministradorAsync(actor) || !await permisos.TienePermisoAsync(actor, "TURNO_MODIFICAR"))
                return ServiceResult.Error("Acceso reservado a ADMIN.");
            var config = await db.ConfiguracionRecepcion.SingleAsync();
            await db.Entry(config).ReloadAsync();
            if (fecha.HasValue)
            {
                var dia = fecha.Value.Date;
                var excepcion = await db.CuposRecepcionFecha.FindAsync(dia);
                if (excepcion != null) await db.Entry(excepcion).ReloadAsync();
                if (eliminar) { if (excepcion != null) db.CuposRecepcionFecha.Remove(excepcion); }
                else if (excepcion == null) db.CuposRecepcionFecha.Add(new CupoRecepcionFecha { Fecha = dia, Cupo = cupo });
                else excepcion.Cupo = cupo;
            }
            else { config.CupoDiario = cupo; config.ToleranciaMinutos = tolerancia; config.DiasMaximosReserva = diasMaximos ?? config.DiasMaximosReserva; config.MesesSinVolver = mesesSinVolver ?? config.MesesSinVolver; }
            if (auditoria == null) throw new InvalidOperationException("Auditoría no disponible.");
            auditoria.RegistrarOperacion("AGENDA_CONFIGURADA", "ConfiguracionRecepcion", 1, actor,
                fecha.HasValue ? $"Fecha {fecha:yyyy-MM-dd}; cupo {cupo}; eliminar excepción {eliminar}." : $"Cupo diario {cupo}; tolerancia {tolerancia} minutos; anticipación máxima {config.DiasMaximosReserva} días; recordatorio para volver: {(config.MesesSinVolver == 0 ? "desactivado" : $"{config.MesesSinVolver} meses")}.");
            await db.SaveChangesAsync();
            var resumenDia = fecha.HasValue ? await DiaAsync(fecha.Value) : (Cupo: 0, Ocupados: 0);
            var exceso = fecha.HasValue ? resumenDia.Ocupados > resumenDia.Cupo :
                await db.Turnos.AsNoTracking().Where(t => t.FechaInicio >= DateTime.Today &&
                    (t.Estado == EstadoTurno.Confirmado || t.Estado == EstadoTurno.Finalizado) &&
                    !db.CuposRecepcionFecha.Any(e => e.Fecha == t.FechaInicio.Date))
                    .GroupBy(t => t.FechaInicio.Date).AnyAsync(g => g.Count() > cupo);
            await tx.CommitAsync();
            return ServiceResult.Ok(exceso ? "Configuración guardada. Advertencia: hay reservas por encima del cupo; se conservaron todas." : "Configuración guardada. No se cancelaron reservas.");
        }
        catch { await tx.RollbackAsync(); db.ChangeTracker.Clear(); throw; }
    }
    public async Task<Models.ViewModels.ConfiguracionAgendaViewModel?> ConsultarAsync(int actor, DateTime fecha)
    {
        if (!await permisos.EsAdministradorAsync(actor) || !await permisos.TienePermisoAsync(actor, "TURNO_VER")) return null;
        await ActualizarAusenciasAsync();
        var c = await ConfiguracionAsync(); var dia = await DiaAsync(fecha);
        var presentes = db.IngresosVehiculo.AsNoTracking().Where(i => i.FechaEgreso == null);
        return new() { CupoDiario = c.CupoDiario, ToleranciaMinutos = c.ToleranciaMinutos, DiasMaximosReserva = c.DiasMaximosReserva, MesesSinVolver = c.MesesSinVolver, Fecha = fecha.Date,
            CupoFecha = dia.Cupo, Ocupados = dia.Ocupados,
            Excepciones = await db.CuposRecepcionFecha.AsNoTracking().OrderBy(e => e.Fecha).ToListAsync(),
            Presentes = await presentes.CountAsync(),
            Pendientes = await presentes.CountAsync(i => i.OrdenTrabajo != null &&
                (i.OrdenTrabajo.EstadoActual == EstadoOrden.Pendiente || i.OrdenTrabajo.EstadoActual == EstadoOrden.Diagnostico ||
                 i.OrdenTrabajo.EstadoActual == EstadoOrden.EsperandoAprobacion || i.OrdenTrabajo.EstadoActual == EstadoOrden.Aprobado || i.OrdenTrabajo.EstadoActual == EstadoOrden.EnReparacion)),
            Finalizados = await presentes.CountAsync(i => i.OrdenTrabajo != null && i.OrdenTrabajo.EstadoActual == EstadoOrden.Finalizado),
            Rechazados = await presentes.CountAsync(i => i.OrdenTrabajo != null && i.OrdenTrabajo.EstadoActual == EstadoOrden.Rechazado) };
    }
}
