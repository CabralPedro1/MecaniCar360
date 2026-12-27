using MecaniCar360.Data;
using MecaniCar360.Helpers;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services;

public enum ResultadoAviso { Enviado, SinCorreo, Fallido }

/// Correos al cliente sobre su turno o su vehículo. Se llaman después de confirmar la operación:
/// un problema con el correo nunca la revierte ni la hace fallar, sólo se informa a quien la hizo.
public class AvisosClienteService(MecaniCarContext db, EmailService correo, IConfiguration configuracion, ILogger<AvisosClienteService> logger)
{
    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromSeconds(15);

    public sealed record Correo(string Asunto, string Titulo, string[] Parrafos, string? Destacado = null, string? Importante = null, string? Pie = null);

    public Task<ResultadoAviso> TurnoReprogramadoAsync(int turnoId, DateTime anterior, ReglasLlegada reglas) =>
        EnviarAsync($"turno {turnoId}", async () =>
        {
            var t = await TurnoAsync(turnoId);
            return (t.Persona, Reprogramacion(t.Que, anterior, t.Fecha, reglas));
        });

    public Task<ResultadoAviso> TurnoCanceladoAsync(int turnoId) => EnviarAsync($"turno {turnoId}", async () =>
    {
        var t = await TurnoAsync(turnoId);
        return (t.Persona, Cancelacion(t.Que, t.Fecha));
    });

    /// El trabajo terminó o la orden se cerró antes: en los dos casos el cliente tiene que pasar a buscar el vehículo.
    public Task<ResultadoAviso> VehiculoParaRetirarAsync(int ordenId, bool reparado) => EnviarAsync($"orden {ordenId}", async () =>
    {
        var o = await db.OrdenesTrabajo.AsNoTracking().Where(o => o.Id == ordenId).Select(o => new
        {
            Persona = new Destinatario(o.IngresoVehiculo.Turno.Cliente.Nombre, o.IngresoVehiculo.Turno.Cliente.Email, o.IngresoVehiculo.Turno.Cliente.Activo),
            Patente = o.IngresoVehiculo.VehiculoPatenteSnapshot
        }).SingleAsync();
        return (o.Persona, Retiro(ordenId, o.Patente, reparado));
    });

    public Task<ResultadoAviso> RecordatorioTurnoAsync(int turnoId, ReglasLlegada reglas) => EnviarAsync($"turno {turnoId}", async () =>
    {
        var t = await TurnoAsync(turnoId);
        return (t.Persona, Recordatorio(t.Que, t.Fecha, reglas));
    });

    public Task<ResultadoAviso> VolverAlTallerAsync(int personaId, DateTime ultimaVisita) => EnviarAsync($"cliente {personaId}", async () =>
        (await db.Personas.AsNoTracking().Where(p => p.Id == personaId)
            .Select(p => new Destinatario(p.Nombre, p.Email, p.Activo)).SingleAsync(), Regreso(ultimaVisita)));

    public static Correo Recordatorio(string que, DateTime fecha, ReglasLlegada reglas) => new(
        $"Recordatorio: su turno es el {fecha:dd/MM/yyyy HH:mm} — MecaniCar360", "Lo esperamos mañana",
        [$"Le recordamos su turno ({que}):"], $"{fecha:dd/MM/yyyy} a las {fecha:HH:mm}", reglas.Aviso(),
        "Si no puede venir, cámbielo o cancélelo desde Mis turnos para liberar el horario.");

    public static Correo Regreso(DateTime ultimaVisita) => new(
        "¿Es hora de un control para su vehículo? — MecaniCar360", "Hace tiempo que no lo vemos",
        [$"Su última visita al taller fue el {ultimaVisita:dd/MM/yyyy}. Un control a tiempo suele evitar reparaciones más caras.",
         "Puede ver los servicios disponibles y sacar un turno desde el portal."],
        Pie: "Es un recordatorio automático. Si ya hizo el control, no hace falta que haga nada.");

    public static Correo Reprogramacion(string que, DateTime anterior, DateTime nueva, ReglasLlegada reglas) => new(
        $"Su turno cambió al {nueva:dd/MM/yyyy HH:mm} — MecaniCar360", "Su turno fue reprogramado",
        [$"Cambió la fecha de su turno ({que}). Antes era el {anterior:dd/MM/yyyy} a las {anterior:HH:mm}. La nueva fecha es:"],
        $"{nueva:dd/MM/yyyy} a las {nueva:HH:mm}", reglas.Aviso(),
        "Si no puede venir en ese horario, cámbielo o cancélelo desde Mis turnos, o comuníquese con el taller.");

    public static Correo Cancelacion(string que, DateTime fecha) => new(
        $"Se canceló su turno del {fecha:dd/MM/yyyy HH:mm} — MecaniCar360", "El taller canceló su turno",
        [$"Se canceló su turno del {fecha:dd/MM/yyyy} a las {fecha:HH:mm} ({que}). No hace falta que se presente.",
         "Puede sacar otro turno desde el portal o comunicarse con el taller."]);

    public static Correo Retiro(int ordenId, string? patente, bool reparado)
    {
        var vehiculo = string.IsNullOrWhiteSpace(patente) ? "su vehículo" : $"su vehículo {patente}";
        return new($"Ya puede retirar {vehiculo} — MecaniCar360", "Su vehículo está listo para retirar",
            [reparado ? $"Terminamos el trabajo en {vehiculo} (orden #{ordenId})."
                : $"La orden #{ordenId} de {vehiculo} se cerró sin completar la reparación. Puede ver el detalle en el portal.",
             "Puede pasar a retirarlo en el horario del taller. Se entrega una vez pagada la factura."]);
    }

    /// Lo que se agrega al mensaje del empleado, para que sepa si tiene que llamar al cliente.
    public static string ParaElEmpleado(ResultadoAviso? resultado) => resultado switch
    {
        ResultadoAviso.Enviado => " Se le avisó al cliente por correo.",
        ResultadoAviso.SinCorreo => " El cliente no tiene un correo cargado: comuníqueselo.",
        ResultadoAviso.Fallido => " No se pudo enviar el correo al cliente: comuníqueselo.",
        _ => ""
    };

    private sealed record Destinatario(string? Nombre, string? Email, bool Activo);

    private async Task<(Destinatario Persona, string Que, DateTime Fecha)> TurnoAsync(int id)
    {
        var t = await db.Turnos.AsNoTracking().Where(t => t.Id == id).Select(t => new
        {
            Persona = new Destinatario(t.Cliente.Nombre, t.Cliente.Email, t.Cliente.Activo),
            t.FechaInicio, t.Tipo, t.ServicioNombre, Patente = t.Vehiculo == null ? null : t.Vehiculo.Patente
        }).SingleAsync();
        return (t.Persona, PresentacionTurno.Trabajo(t.ServicioNombre, t.Tipo) + (t.Patente == null ? "" : $", vehículo {t.Patente}"), t.FechaInicio);
    }

    private async Task<ResultadoAviso> EnviarAsync(string recurso, Func<Task<(Destinatario Persona, Correo Correo)>> preparar)
    {
        try
        {
            var (persona, c) = await preparar();
            if (!persona.Activo || string.IsNullOrWhiteSpace(persona.Email)) return ResultadoAviso.SinCorreo;
            var mensaje = PlantillaCorreo.Construir(c.Titulo, persona.Nombre, c.Parrafos,
                UsuarioService.IngresoBoton(configuracion), c.Destacado, c.Importante, c.Pie == null ? null : [c.Pie]);
            await correo.EnviarPlantillaAsync(persona.Email, c.Asunto, mensaje).WaitAsync(EsperaMaxima);
            return ResultadoAviso.Enviado;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Operación confirmada; no se pudo enviar el correo al cliente del {Recurso}.", recurso);
            return ResultadoAviso.Fallido;
        }
    }
}
