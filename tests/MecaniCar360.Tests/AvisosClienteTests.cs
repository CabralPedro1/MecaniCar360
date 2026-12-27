using System.Reflection;
using MecaniCar360.Controllers;
using MecaniCar360.Data;
using MecaniCar360.Helpers;
using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using MecaniCar360.Attributes;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MecaniCar360.Tests;

public class AvisosClienteTests
{
    private static readonly DateTime Antes = new(2026, 12, 28, 9, 0, 0), Nueva = new(2026, 12, 30, 15, 30, 0);

    [Fact]
    public void Reprogramacion_DiceLaFechaAnteriorLaNuevaYElMargenDeLlegada()
    {
        var c = AvisosClienteService.Reprogramacion("Frenos, vehículo AB123CD", Antes, Nueva, new ReglasLlegada(15, 30));
        Assert.Contains("30/12/2026 15:30", c.Asunto);
        Assert.Contains("28/12/2026 a las 09:00", c.Parrafos[0]);
        Assert.Contains("Frenos, vehículo AB123CD", c.Parrafos[0]);
        Assert.Equal("30/12/2026 a las 15:30", c.Destacado);
        Assert.Equal(new ReglasLlegada(15, 30).Aviso(), c.Importante);
    }

    [Fact]
    public void Cancelacion_DiceQueTurnoEraYNoRepiteElMotivoInterno()
    {
        var c = AvisosClienteService.Cancelacion("Diagnóstico", Antes);
        Assert.Contains("28/12/2026 09:00", c.Asunto);
        Assert.Contains("Diagnóstico", c.Parrafos[0]);
        Assert.DoesNotContain("otivo", string.Join(' ', c.Parrafos));
    }

    [Theory]
    [InlineData(true, "AB123CD", "Terminamos el trabajo en su vehículo AB123CD")]
    [InlineData(true, null, "Terminamos el trabajo en su vehículo (orden #7)")]
    [InlineData(false, "AB123CD", "sin completar la reparación")]
    public void Retiro_DistingueTrabajoTerminadoDeOrdenCerrada(bool reparado, string? patente, string esperado)
    {
        var c = AvisosClienteService.Retiro(7, patente, reparado);
        Assert.Contains(esperado, c.Parrafos[0]);
        Assert.Contains("pagada la factura", c.Parrafos[1]);
    }

    [Fact]
    public void ParaElEmpleado_DiceSiTieneQueAvisarElMismo()
    {
        Assert.Equal("", AvisosClienteService.ParaElEmpleado(null));
        Assert.DoesNotContain("comuníqueselo", AvisosClienteService.ParaElEmpleado(ResultadoAviso.Enviado));
        Assert.Contains("comuníqueselo", AvisosClienteService.ParaElEmpleado(ResultadoAviso.SinCorreo));
        Assert.Contains("comuníqueselo", AvisosClienteService.ParaElEmpleado(ResultadoAviso.Fallido));
    }

    // La operación ya se guardó: que falle la base o el correo no puede llegar como error a quien la hizo.
    [Fact]
    public async Task SiElAvisoFalla_NoSeRompeLaOperacion()
    {
        var configuracion = new ConfigurationBuilder().Build();
        await using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().Options);
        var avisos = new AvisosClienteService(db, new EmailService(configuracion), configuracion, NullLogger<AvisosClienteService>.Instance);
        Assert.Equal(ResultadoAviso.Fallido, await avisos.TurnoCanceladoAsync(1));
        Assert.Equal(ResultadoAviso.Fallido, await avisos.TurnoReprogramadoAsync(1, Antes, new ReglasLlegada(15, 30)));
        Assert.Equal(ResultadoAviso.Fallido, await avisos.VehiculoParaRetirarAsync(1, true));
    }

    [Theory]
    [InlineData("Frenos", TipoTurno.Servicio, "Frenos")]
    [InlineData(null, TipoTurno.Diagnostico, "Diagnóstico")]
    [InlineData("", TipoTurno.Servicio, "Servicio")]
    public void Trabajo_MuestraElServicioElegido(string? servicio, TipoTurno tipo, string esperado) =>
        Assert.Equal(esperado, PresentacionTurno.Trabajo(servicio, tipo));

    [Fact]
    public void ReprogramarTurno_DelPortal_ExigePoderCancelarYSacarTurno()
    {
        var accion = typeof(PortalClienteController).GetMethod(nameof(PortalClienteController.ReprogramarTurno))!;
        Assert.NotNull(accion.GetCustomAttribute<HttpPostAttribute>());
        Assert.NotNull(accion.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        Assert.Equal(2, accion.GetCustomAttributes<PermisoAttribute>().Count());
        Assert.Equal(9, (int)TipoRecursoNotificacion.TurnoPropio);
    }
}
