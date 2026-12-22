using System.Reflection;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using MecaniCar360.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MecaniCar360.Tests;

public class TurnoConsultasTests
{
    [Fact]
    public void PortalSeleccionaTresConfirmadosMasCercanosSinTurnosPasados()
    {
        var ahora = new DateTime(2026, 12, 22, 10, 0, 0);
        Turno Cita(int id, int horas, EstadoTurno estado = EstadoTurno.Confirmado) =>
            new() { Id = id, FechaInicio = ahora.AddHours(horas), Estado = estado };
        var propios = new[]
        {
            Cita(1, -1), Cita(2, 1, EstadoTurno.Cancelado), Cita(3, 1, EstadoTurno.Finalizado),
            Cita(4, 1, EstadoTurno.ClienteAusente), Cita(5, 48), Cita(6, 24), Cita(7, 0),
            Cita(9, 2), Cita(8, 2)
        }.AsQueryable();
        var metodo = typeof(TurnoService).GetMethod("ProximosDelPortal", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.NotNull(metodo);
        var resultado = Assert.IsAssignableFrom<IQueryable<Turno>>(metodo.Invoke(null, new object[] { propios, ahora }));
        Assert.Equal(new[] { 7, 8, 9 }, resultado.Select(t => t.Id));
    }

    [Theory]
    [InlineData("todos", QueryTrackingBehavior.TrackAll)]
    [InlineData("detalle", QueryTrackingBehavior.TrackAll)]
    [InlineData("propios", QueryTrackingBehavior.TrackAll)]
    [InlineData("propio", QueryTrackingBehavior.TrackAll)]
    [InlineData("todos", QueryTrackingBehavior.NoTracking)]
    [InlineData("detalle", QueryTrackingBehavior.NoTracking)]
    [InlineData("propios", QueryTrackingBehavior.NoTracking)]
    [InlineData("propio", QueryTrackingBehavior.NoTracking)]
    public void ConsultaExtraida_ConservaExpresionYSqlAnterior(string caso, QueryTrackingBehavior tracking)
    {
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>()
            .UseSqlServer("Server=127.0.0.1,1;Database=SoloMetadatos;Integrated Security=true;Connect Timeout=1")
            .UseQueryTrackingBehavior(tracking).Options);
        var servicio = new TurnoService(db, null!, null!, null!, null!, null!);
        var metodo = typeof(TurnoService).GetMethod(
            caso == "propios" ? "ConsultarConVehiculo" : "ConsultarConDetalle",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(metodo);
        var actual = Assert.IsAssignableFrom<IQueryable<Turno>>(metodo.Invoke(servicio, null));

        // Referencia independiente: grafo utilizado antes de extraer las consultas.
        IQueryable<Turno> anterior = db.Turnos
            .Include(t => t.Vehiculo).ThenInclude(v => v!.Marca)
            .Include(t => t.Vehiculo).ThenInclude(v => v!.Modelo);
        if (caso != "propios")
            anterior = anterior.Include(t => t.Cliente)
                .Include(t => t.IngresoVehiculo).ThenInclude(i => i!.OrdenTrabajo);

        IQueryable<Turno> AplicarCondiciones(IQueryable<Turno> consulta) => caso switch
        {
            "todos" => consulta.OrderBy(t => t.FechaInicio),
            "detalle" => consulta.Where(t => t.Id == 17).Take(1),
            "propios" => consulta.Where(t => t.ClienteId == 23).OrderByDescending(t => t.FechaInicio),
            "propio" => consulta.Where(t => t.Id == 17 && t.ClienteId == 23).Take(1),
            _ => throw new InvalidOperationException()
        };
        anterior = AplicarCondiciones(anterior);
        actual = AplicarCondiciones(actual);
        Assert.Equal(anterior.Expression.ToString(), actual.Expression.ToString());
        Assert.Equal(anterior.ToQueryString(), actual.ToQueryString());
        Assert.Equal(tracking, db.ChangeTracker.QueryTrackingBehavior);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }
}
