using System.Reflection;
using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using MecaniCar360.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;
namespace MecaniCar360.Concurrency;

public sealed partial class SqlConcurrencyTests
{
    private static Task<int> Ausencias(ActorContext scope) => (Task<int>)typeof(RecepcionAgendaService)
        .GetMethod("ActualizarAusenciasAsync", BindingFlags.NonPublic | BindingFlags.Instance)!
        .Invoke(scope.AgendaRecepcion, new object[] { CancellationToken.None })!;

    [SqlConcurrencyTheory, Trait("Category", "SqlConcurrency"), Trait("Security", "CUPOS")]
    [InlineData(false)] [InlineData(true)]
    public async Task Cupos_UltimoDiarioOFechaBloqueada(bool bloquear)
    {
        var env = new ConcurrencyEnvironment();
        try
        {
            var f = await ConcurrencyFixtures.CreateAsync(env);
            await using (var setup = await env.OpenAsync(f.Admin))
                Assert.True((await setup.AgendaRecepcion.GuardarAsync(f.Admin, 1, 30, f.Slot.Date)).Exitoso);
            var (a,b) = bloquear
                ? await Race(env, f.Admin, f.Admin, "ConfiguracionRecepcion",
                    async s => Outcome.From(await s.AgendaRecepcion.GuardarAsync(f.Admin, 0, 30, f.Slot.Date)),
                    async s => Outcome.From(await s.Turnos.CrearAsync(f.Client, f.Vehicles[1], TipoTurno.Diagnostico, f.Slot, f.Label, f.Admin)))
                : await Race(env, f.Admin, f.Admin, "Turnos",
                    async s => Outcome.From(await s.Turnos.CrearAsync(f.Client, f.Vehicles[0], TipoTurno.Diagnostico, f.Slot, f.Label, f.Admin)),
                    async s => Outcome.From(await s.Turnos.CrearAsync(f.Client, f.Vehicles[1], TipoTurno.Diagnostico, f.Slot.AddMinutes(45), f.Label, f.Admin)));
            Assert.True(a.Success, a.Message); Assert.False(b.Success);
            Assert.Equal("No hay cupo de recepción para esa fecha.", b.Message);
            await using var read = await env.OpenAsync();
            var turnos = await read.Db.Turnos.AsNoTracking().Where(t => t.ClienteId == f.Client).ToListAsync();
            Assert.Equal(bloquear ? 0 : 1, turnos.Count);
            Assert.All(turnos, t => Assert.Equal(EstadoTurno.Confirmado, t.Estado));
        }
        finally { await env.VerifyAsync(); }
    }

    [SqlConcurrencyTheory, Trait("Category", "SqlConcurrency"), Trait("Security", "CUPOS")]
    [InlineData(false)] [InlineData(true)]
    public async Task Ausencias_Concurrentes_ConsumenUnaSolaTransicion(bool pendiente)
    {
        var env = new ConcurrencyEnvironment();
        try
        {
            var f = await ConcurrencyFixtures.CreateAsync(env);
            var id = await f.TurnoAsync(env, pendiente ? EstadoTurno.Pendiente : EstadoTurno.Confirmado);
            await using (var setup = await env.OpenAsync(f.Admin))
            {
                var t = await setup.Db.Turnos.SingleAsync(t => t.Id == id);
                t.FechaInicio = DateTime.Now.AddMinutes(-35);
                await setup.Db.SaveChangesAsync();
            }
            int uno = -1, dos = -1;
            await Race(env, f.Admin, f.Admin, "Turnos",
                async s => { uno = await Ausencias(s); return new Outcome(true, "Procesado"); },
                async s => { dos = await Ausencias(s); return new Outcome(true, "Procesado"); });
            Assert.Equal(1, uno); Assert.Equal(0, dos);
            await using var read = await env.OpenAsync();
            Assert.Equal(EstadoTurno.ClienteAusente, (await read.Db.Turnos.AsNoTracking().SingleAsync(t => t.Id == id)).Estado);
            Assert.Equal(1, await read.Db.TurnoEstados.CountAsync(h => h.TurnoId == id && h.Estado == EstadoTurno.ClienteAusente));
            Assert.Equal(1, await read.Db.Auditorias.CountAsync(a => a.EntidadId == id && a.Entidad == "Turno" && a.Accion == "CLIENTE_AUSENTE_AUTOMATICO" && a.UsuarioId == null));
        }
        finally { await env.VerifyAsync(); }
    }

    [SqlConcurrencyTheory, Trait("Category", "SqlConcurrency"), Trait("Security", "CUPOS")]
    [InlineData(false)] [InlineData(true)]
    public async Task Recepcion_ContraRevisionAusencias_DentroDeTolerancia(bool revisionPrimero)
    {
        var env = new ConcurrencyEnvironment();
        try
        {
            var f = await ConcurrencyFixtures.CreateAsync(env);
            var id = await f.TurnoAsync(env, EstadoTurno.Confirmado, true);
            async Task<Outcome> Revision(ActorContext s) { Assert.Equal(0, await Ausencias(s)); return new(true, "Sin vencimientos"); }
            async Task<Outcome> Recibir(ActorContext s)
            {
                var resultado = await s.Recepcion.RegistrarIngresoYCrearOrdenAsync(f.Reception(id), f.Admin);
                return new Outcome(resultado.Exitoso, resultado.Mensaje);
            }
            var (a,b) = await Race(env, f.Admin, f.Admin, "Turnos",
                s => revisionPrimero ? Revision(s) : Recibir(s), s => revisionPrimero ? Recibir(s) : Revision(s));
            Assert.True(a.Success, a.Message); Assert.True(b.Success, b.Message);
            await using var read = await env.OpenAsync();
            Assert.Equal(EstadoTurno.Finalizado, (await read.Db.Turnos.AsNoTracking().SingleAsync(t => t.Id == id)).Estado);
            Assert.Equal(1, await read.Db.IngresosVehiculo.CountAsync(i => i.TurnoId == id));
            Assert.Equal(1, await read.Db.OrdenesTrabajo.CountAsync(o => o.IngresoVehiculo.TurnoId == id));
            Assert.Equal(0, await read.Db.TurnoEstados.CountAsync(h => h.TurnoId == id && h.Estado == EstadoTurno.ClienteAusente));
        }
        finally { await env.VerifyAsync(); }
    }

    [SqlConcurrencyTheory, Trait("Category", "SqlConcurrency"), Trait("Security", "CUPOS")]
    [InlineData(false)] [InlineData(true)]
    public async Task Cupos_ReduccionYRestitucion_ConservanReservas(bool eliminarExcepcion)
    {
        var env = new ConcurrencyEnvironment();
        try
        {
            var f = await ConcurrencyFixtures.CreateAsync(env);
            await using(var actor = await env.OpenAsync(f.Admin))
            {
                Assert.True((await actor.AgendaRecepcion.GuardarAsync(f.Admin, 1, 30, f.Slot.Date)).Exitoso);
                Assert.True((await actor.Turnos.CrearAsync(f.Client, f.Vehicles[0], TipoTurno.Diagnostico, f.Slot, f.Label, f.Admin)).Exitoso);
                var reduccion = await actor.AgendaRecepcion.GuardarAsync(f.Admin, 0, 30, f.Slot.Date);
                Assert.True(reduccion.Exitoso); Assert.Contains("Advertencia", reduccion.Mensaje);
                Assert.False((await actor.Turnos.CrearAsync(f.Client, f.Vehicles[1], TipoTurno.Diagnostico, f.Slot.AddMinutes(45), f.Label, f.Admin)).Exitoso);
                var id = await actor.Db.Turnos.Where(t => t.ClienteId == f.Client).Select(t => t.Id).SingleAsync();
                // Reprogramar dentro del mismo día no aumenta el cupo diario.
                Assert.True((await actor.Turnos.ReprogramarAsync(id, f.Slot.AddMinutes(45), f.Admin)).Exitoso);
                if (eliminarExcepcion)
                {
                    Assert.True((await actor.AgendaRecepcion.GuardarAsync(f.Admin, 0, 30, f.Slot.Date, true)).Exitoso);
                    Assert.True((await actor.Turnos.CrearAsync(f.Client, f.Vehicles[1], TipoTurno.Diagnostico, f.Slot, f.Label, f.Admin)).Exitoso);
                }
                else
                {
                    Assert.True((await actor.AgendaRecepcion.GuardarAsync(f.Admin, 1, 30, f.Slot.Date)).Exitoso);
                    Assert.True((await actor.Turnos.CancelarAsync(id, f.Admin)).Exitoso);
                    Assert.True((await actor.Turnos.CrearAsync(f.Client, f.Vehicles[1], TipoTurno.Diagnostico, f.Slot, f.Label, f.Admin)).Exitoso);
                }
            }
            await using var read = await env.OpenAsync();
            var turnos = await read.Db.Turnos.AsNoTracking().Where(t => t.ClienteId == f.Client).ToListAsync();
            Assert.Equal(2, turnos.Count); // Ninguna reducción elimina turnos ni historia.
            Assert.Equal(eliminarExcepcion ? 2 : 1, turnos.Count(t => t.Estado == EstadoTurno.Confirmado));
            Assert.Equal(eliminarExcepcion ? 0 : 1, await read.Db.CuposRecepcionFecha.CountAsync(e => e.Fecha == f.Slot.Date));
        }
        finally { await env.VerifyAsync(); }
    }
}
