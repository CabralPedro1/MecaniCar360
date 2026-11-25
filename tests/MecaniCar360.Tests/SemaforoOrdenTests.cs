using MecaniCar360.Helpers;
using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using Xunit;
namespace MecaniCar360.Tests;

public class SemaforoOrdenTests
{
    public static IEnumerable<object[]> Limites() {
        foreach (var estado in new[] { EstadoOrden.Pendiente, EstadoOrden.Diagnostico, EstadoOrden.EsperandoAprobacion, EstadoOrden.Aprobado, EstadoOrden.EnReparacion })
            for (int dias = 0; dias <= 8; dias++) yield return new object[] { estado, dias,
                dias >= (estado == EstadoOrden.Diagnostico ? 3 : 7) ? "Rojo" : dias >= (estado == EstadoOrden.Diagnostico ? 2 : 4) ? "Amarillo" : "Verde" };
    }
    public static OrdenTrabajo Orden(EstadoOrden estado, DateTime inicio) {
        var o = new OrdenTrabajo { Id = 1, FechaInicio = inicio.AddDays(-1), EstadoActual = estado };
        o.HistorialEstados.Add(new() { Id = 1, OrdenTrabajoId = 1, Estado = EstadoOrden.Pendiente, Fecha = estado == EstadoOrden.Pendiente ? inicio : inicio.AddDays(-1) });
        if (estado != EstadoOrden.Pendiente) o.HistorialEstados.Add(new() { Id = 2, OrdenTrabajoId = 1, Estado = estado, Fecha = inicio });
        return o;
    }
    [Theory, MemberData(nameof(Limites))]
    public void LimitesCalendario(EstadoOrden estado, int dias, string color) {
        var inicio = new DateTime(2026, 11, 1, 23, 59, 0);
        var r = SemaforoOrden.Calcular(Orden(estado, inicio), new DateTimeOffset(inicio.Date.AddDays(dias).AddHours(23).AddMinutes(59), TimeSpan.Zero), TimeZoneInfo.Utc);
        Assert.Equal(color, r.Color); Assert.Equal(dias, r.Dias); Assert.Equal(inicio, r.Desde);
    }
    [Fact]
    public void RepetirEstadoNoReinicia_PeroVolverTrasOtroEstadoSi() {
        var inicio = new DateTime(2026, 11, 1);
        var o = Orden(EstadoOrden.Diagnostico, inicio);
        o.HistorialEstados.Add(new() { Id = 3, OrdenTrabajoId = 1, Estado = EstadoOrden.Diagnostico, Fecha = inicio.AddDays(2) });
        var ahora = new DateTimeOffset(inicio.AddDays(3), TimeSpan.Zero);
        Assert.Equal(3, SemaforoOrden.Calcular(o, ahora, TimeZoneInfo.Utc).Dias);
        o.HistorialEstados.Add(new() { Id = 4, OrdenTrabajoId = 1, Estado = EstadoOrden.EsperandoAprobacion, Fecha = inicio.AddDays(2).AddHours(1) });
        o.HistorialEstados.Add(new() { Id = 5, OrdenTrabajoId = 1, Estado = EstadoOrden.Diagnostico, Fecha = inicio.AddDays(3) });
        Assert.Equal(0, SemaforoOrden.Calcular(o, ahora, TimeZoneInfo.Utc).Dias);
    }
    [Theory]
    [InlineData(EstadoOrden.Finalizado)] [InlineData(EstadoOrden.Rechazado)] [InlineData(EstadoOrden.Entregado)]
    public void TerminalSinSemaforo(EstadoOrden estado) {
        var r = SemaforoOrden.Calcular(new() { EstadoActual = estado }, DateTimeOffset.UtcNow, TimeZoneInfo.Utc);
        Assert.True(r.Terminal); Assert.Null(r.Color); Assert.Null(r.Dias);
    }
    [Theory]
    [InlineData("vacio")] [InlineData("sinInicial")] [InlineData("ultimoDistinto")] [InlineData("futuro")]
    [InlineData("otraOrden")] [InlineData("fechaInvalida")] [InlineData("secuencia")]
    public void InconsistenteNoEstima(string caso) {
        var inicio = new DateTime(2026, 11, 1); var o = Orden(EstadoOrden.Diagnostico, inicio);
        switch(caso) {
            case "vacio": o.HistorialEstados.Clear(); break;
            case "sinInicial": o.HistorialEstados.RemoveAt(0); break;
            case "ultimoDistinto": o.EstadoActual = EstadoOrden.Aprobado; break;
            case "futuro": o.HistorialEstados[1].Fecha = inicio.AddYears(1); break;
            case "otraOrden": o.HistorialEstados[1].OrdenTrabajoId = 99; break;
            case "fechaInvalida": o.HistorialEstados[1].Fecha = default; break;
            case "secuencia": o.HistorialEstados[0].Id = 3; break;
        }
        var r = SemaforoOrden.Calcular(o, new DateTimeOffset(inicio.AddDays(1), TimeSpan.Zero), TimeZoneInfo.Utc);
        Assert.Null(r.Color); Assert.Null(r.Dias); Assert.False(r.Terminal);
    }
    [Theory]
    [InlineData("Index", "ORDEN_VER")]
    [InlineData("Pendientes", "ORDEN_VER")]
    [InlineData("DeMecanico", "ORDEN_VER")]
    [InlineData("Detalle", "ORDEN_VER_DETALLE")]
    [InlineData("MisOrdenes", "CLIENTE_ORDEN_VER")]
    [InlineData("Propia", "CLIENTE_ORDEN_VER")]
    public void IndicadorNoIntroduceAccesoSinPatente(string accion, string patente)
    {
        var metodo = typeof(MecaniCar360.Controllers.OrdenTrabajoController).GetMethod(accion)!;
        var atributo = metodo.CustomAttributes.Single(a => a.AttributeType == typeof(MecaniCar360.Attributes.PermisoAttribute));
        Assert.Equal(patente, atributo.ConstructorArguments[0].Value);
    }
    [Fact]
    public void ClienteConservaTitularidadYSinSerializarHistorial()
    {
        var fuente = CalificacionEntregaTests.Fuente("Services/OrdenTrabajoService.cs");
        var propias = fuente[fuente.IndexOf("public async Task<ServiceResult<List<OrdenTrabajo>>> ObtenerPropiasAsync")..];
        Assert.Contains("o.IngresoVehiculo.Turno.ClienteId == usuario.PersonaId", propias);
        Assert.Contains("o.Id == ordenTrabajoId && o.IngresoVehiculo.Turno.ClienteId == usuario.PersonaId", propias);
        var controller = CalificacionEntregaTests.Fuente("Controllers/OrdenTrabajoController.cs");
        Assert.Contains("new { o.Id, o.EstadoActual, o.FechaInicio, o.FechaFin }", controller);
    }
    [Fact]
    public void UsaMedianocheCivil_NoDuracion24HorasNiFechaUtc() {
        var zona = TimeZoneInfo.CreateCustomTimeZone("PruebaArgentina", TimeSpan.FromHours(-3), "Argentina", "Argentina");
        var o = Orden(EstadoOrden.Diagnostico, new DateTime(2026, 11, 1, 23, 59, 0));
        Assert.Equal(0, SemaforoOrden.Calcular(o, new DateTimeOffset(2026,11,2,2,59,30,TimeSpan.Zero), zona).Dias);
        Assert.Equal(1, SemaforoOrden.Calcular(o, new DateTimeOffset(2026,11,2,3,0,0,TimeSpan.Zero), zona).Dias);
    }
}
