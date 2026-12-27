using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services;

public class RecordatoriosService(MecaniCarContext db, NotificacionService notificaciones, AvisosClienteService avisos,
    RecepcionAgendaService agenda, AgendaService horarios)
{
    /// Después de tres avisos sin respuesta no se insiste: quien no volvió no quiere más correos.
    public const int MaximoAvisos = 3;
    private const int LotePorRevision = 50;

    public sealed record ClienteAusente(int Id, DateTime UltimaVisita);

    /// Número de aviso que corresponde hoy: 1 al cumplirse el plazo, 2 al doble, 3 al triple; 0 si no toca ninguno.
    /// Los clientes que dejaron de venir hace más tiempo no reciben nada al activar la función.
    public static int NumeroDeAviso(DateTime ultimaVisita, DateTime ahora, int meses)
    {
        if (meses <= 0 || ahora >= ultimaVisita.AddMonths(meses * (MaximoAvisos + 1))) return 0;
        for (var n = MaximoAvisos; n > 0; n--)
            if (ahora >= ultimaVisita.AddMonths(meses * n)) return n;
        return 0;
    }

    /// Los avisos salen de día: nadie quiere un correo del taller a las tres de la mañana.
    public static bool HorarioDeEnvio(DateTime ahora) => ahora.Hour is >= 9 and < 20;

    public IQueryable<Turno> TurnosDeManana(DateTime ahora)
    {
        DateTime desde = ahora.Date.AddDays(1), hasta = ahora.Date.AddDays(2);
        return db.Turnos.AsNoTracking().Where(t => t.Estado == EstadoTurno.Confirmado && t.FechaInicio >= desde && t.FechaInicio < hasta &&
            !db.RecordatoriosCliente.Any(r => r.Tipo == TipoRecordatorio.TurnoDeManana && r.RecursoId == t.Id && r.Referencia == t.FechaInicio));
    }

    /// Cuenta desde la última vez que el cliente retiró un vehículo, cualquiera sea. No molesta a quien tiene
    /// uno en el taller o un turno pendiente.
    public IQueryable<ClienteAusente> ClientesSinVolver(DateTime ahora, int meses)
    {
        DateTime hasta = ahora.AddMonths(-meses), desde = ahora.AddMonths(-meses * (MaximoAvisos + 1));
        return db.Personas.AsNoTracking().Where(p => p.Activo &&
                !db.IngresosVehiculo.Any(i => i.Turno.ClienteId == p.Id && i.FechaEgreso == null) &&
                !db.Turnos.Any(t => t.ClienteId == p.Id && t.Estado == EstadoTurno.Confirmado && t.FechaInicio >= ahora))
            .Select(p => new { p.Id, Ultima = db.IngresosVehiculo.Where(i => i.Turno.ClienteId == p.Id).Max(i => i.FechaEgreso) })
            .Where(x => x.Ultima != null && x.Ultima <= hasta && x.Ultima > desde)
            .OrderBy(x => x.Ultima).Select(x => new ClienteAusente(x.Id, x.Ultima!.Value));
    }

    public async Task EnviarPendientesAsync(DateTime ahora, CancellationToken ct = default)
    {
        if (!HorarioDeEnvio(ahora)) return;
        var configuracion = await agenda.ConfiguracionAsync();
        foreach (var turno in await TurnosDeManana(ahora).OrderBy(t => t.FechaInicio).Take(LotePorRevision).ToListAsync(ct))
        {
            ct.ThrowIfCancellationRequested();
            if (await RegistrarAsync(TipoRecordatorio.TurnoDeManana, turno.Id, turno.FechaInicio, 1, ahora, turno.ClienteId, "Recordatorio de turno",
                    $"Mañana {turno.FechaInicio:dd/MM/yyyy} a las {turno.FechaInicio:HH:mm} tiene el turno #{turno.Id}.", TipoRecursoNotificacion.TurnoPropio, turno.Id, ct))
                await avisos.RecordatorioTurnoAsync(turno.Id, await horarios.ReglasLlegadaAsync());
        }
        var meses = configuracion.MesesSinVolver;
        if (meses <= 0) return;
        var enviados = 0;
        foreach (var cliente in await ClientesSinVolver(ahora, meses).ToListAsync(ct))
        {
            ct.ThrowIfCancellationRequested();
            if (enviados >= LotePorRevision) break;
            var numero = NumeroDeAviso(cliente.UltimaVisita, ahora, meses);
            if (numero == 0) continue;
            if (!await RegistrarAsync(TipoRecordatorio.VolverAlTaller, cliente.Id, cliente.UltimaVisita, numero, ahora, cliente.Id, "Control del vehículo",
                    $"Su última visita al taller fue el {cliente.UltimaVisita:dd/MM/yyyy}. Puede sacar un turno para un control.",
                    TipoRecursoNotificacion.NuevoTurno, cliente.Id, ct)) continue;
            enviados++;
            await avisos.VolverAlTallerAsync(cliente.Id, cliente.UltimaVisita);
        }
    }

    /// Deja constancia y avisa en el portal en una sola escritura; devuelve false si ese aviso ya se había dado.
    private async Task<bool> RegistrarAsync(TipoRecordatorio tipo, int recursoId, DateTime referencia, int numero, DateTime ahora, int personaId,
        string titulo, string mensaje, TipoRecursoNotificacion destino, int destinoId, CancellationToken ct)
    {
        if (await db.RecordatoriosCliente.AnyAsync(r => r.Tipo == tipo && r.RecursoId == recursoId && r.Referencia == referencia && r.Numero == numero, ct))
            return false;
        db.RecordatoriosCliente.Add(new RecordatorioCliente { Tipo = tipo, RecursoId = recursoId, Referencia = referencia, Numero = numero, Fecha = ahora });
        await notificaciones.AgregarAsync(personaId, titulo, mensaje, destino, destinoId);
        try { await db.SaveChangesAsync(ct); return true; }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 }) { return false; }
        finally { db.ChangeTracker.Clear(); }
    }
}
