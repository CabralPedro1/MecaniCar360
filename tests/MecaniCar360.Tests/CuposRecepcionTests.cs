using System.Reflection;
using MecaniCar360.Attributes;
using MecaniCar360.Controllers;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Xunit;
namespace MecaniCar360.Tests;

public class CuposRecepcionTests
{
    [Theory]
    [InlineData(EstadoTurno.Pendiente, true)]
    [InlineData(EstadoTurno.Confirmado, true)]
    [InlineData(EstadoTurno.Finalizado, true)]
    [InlineData(EstadoTurno.Cancelado, false)]
    [InlineData(EstadoTurno.ClienteAusente, false)]
    public void Conteo_IncluyeRecepcionados(EstadoTurno estado, bool esperado) =>
        Assert.Equal(esperado, RecepcionAgendaService.ConsumeCupo(estado));
    [Theory]
    [InlineData(EstadoTurno.Confirmado, 29, false, false)]
    [InlineData(EstadoTurno.Confirmado, 30, false, true)]
    [InlineData(EstadoTurno.Pendiente, 31, false, true)]
    [InlineData(EstadoTurno.Pendiente, 31, true, false)]
    [InlineData(EstadoTurno.Cancelado, 60, false, false)]
    [InlineData(EstadoTurno.Finalizado, 60, true, false)]
    [InlineData(EstadoTurno.ClienteAusente, 60, false, false)]
    [InlineData(EstadoTurno.Confirmado, -1, false, false)]
    public void Ausencia_LimiteYEstados(EstadoTurno estado, int minutos, bool ingreso, bool esperado)
    {
        var ahora = new DateTime(2026, 11, 16, 12, 0, 0);
        Assert.Equal(esperado, RecepcionAgendaService.Vencido(estado, ahora.AddMinutes(-minutos), ingreso, ahora, 30));
    }
    [Fact]
    public void ConsultaDiaria_AislaFechaYTraduceSql()
    {
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(
            "Server=127.0.0.1,1;Database=SoloDiseno;Integrated Security=true").Options);
        var dia = new DateTime(2026, 11, 16);
        var metodo = typeof(RecepcionAgendaService).GetMethod("Reservas", BindingFlags.NonPublic | BindingFlags.Static)!;
        var turnos = Enum.GetValues<EstadoTurno>().Select((e,i) => new Turno { Id=i+1, Estado=e, FechaInicio=dia.AddHours(10) }).ToList();
        turnos.Add(new Turno { Id=9, Estado=EstadoTurno.Confirmado, FechaInicio=dia.AddDays(1) });
        var memoria = (IQueryable<Turno>)metodo.Invoke(null, new object[] { turnos.AsQueryable(), dia })!;
        Assert.Equal(new[] { EstadoTurno.Pendiente, EstadoTurno.Confirmado, EstadoTurno.Finalizado }, memoria.Select(t=>t.Estado).ToArray());
        var sql = ((IQueryable<Turno>)metodo.Invoke(null, new object[] { db.Turnos, dia })!).ToQueryString();
        Assert.Contains("[FechaInicio] >=", sql); Assert.Contains("[FechaInicio] <", sql);
        Assert.Contains("[Estado]", sql);
        Assert.False(db.Database.HasPendingModelChanges());
    }
    [Fact]
    public async Task Configuracion_NoAutorizaActorAusenteNiEscribe()
    {
        using var conn = new FormulariosMutacionesTests.SoloLecturaVacia();
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(conn).Options);
        var servicio = new RecepcionAgendaService(db, new PermisoService(db));
        Assert.False((await servicio.GuardarAsync(7, 0, 30)).Exitoso);
        Assert.Null(await servicio.ConsultarAsync(7, DateTime.Today));
        Assert.NotNull(typeof(ConfiguracionAgendaController).GetCustomAttribute<AdminEfectivoAttribute>());
        foreach(var accion in new[] { "Guardar", "Excepcion" })
            Assert.NotNull(typeof(ConfiguracionAgendaController).GetMethod(accion)!.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
    }
    [Fact]
    public void Alta_ConfirmadaYDisponibilidadDentroDeTransaccion()
    {
        var fuente = CalificacionEntregaTests.Fuente("Services/TurnoService.cs");
        var alta = fuente[fuente.IndexOf("private async Task<ServiceResult> CrearInternoAsync")..fuente.IndexOf("public async Task<ServiceResult> ConfirmarAsync")];
        Assert.DoesNotContain("Estado = EstadoTurno.Pendiente", alta);
        Assert.Equal(2, alta.Split("Estado = EstadoTurno.Confirmado").Length - 1);
        Assert.True(alta.IndexOf("BeginTransactionAsync") < alta.IndexOf("ActualizarAusenciasAsync"));
        Assert.True(alta.IndexOf("ActualizarAusenciasAsync") < alta.IndexOf("var tieneTurnoActivo"));
        Assert.Contains("ValidarAtencionInmediataAsync", alta);
    }

    [Fact]
    public void Migracion_AditivaSinModificarTurnosHistoricos()
    {
        var ops = new MecaniCar360.Migrations.ConfigurarCuposRecepcion().UpOperations;
        Assert.Equal(2, ops.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>().Count());
        var inicial = Assert.Single(ops.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.InsertDataOperation>());
        Assert.Equal("ConfiguracionRecepcion", inicial.Table);
        Assert.Single(ops.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation>());
        Assert.Equal(4, ops.Count);
        Assert.Equal("Recepcionado", MecaniCar360.Helpers.PresentacionTurno.Estado(EstadoTurno.Finalizado));
    }
}
