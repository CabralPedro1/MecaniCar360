using System.Reflection;
using MecaniCar360.Controllers;
using MecaniCar360.Data;
using MecaniCar360.Models.Enums;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MecaniCar360.Tests;

// Sin SQL: contrato de la atención inmediata. El comportamiento con permisos efectivos reales está en TurnoAtencionInmediataSqlTests.
public class AtencionInmediataAutorizacionTests
{
    [Fact]
    public void RutasDelCliente_NoPuedenExpresarAtencionInmediata()
    {
        static bool EsInmediata(string? n) => n != null && n.Contains("inmediata", StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(typeof(TurnoService).GetMethod(nameof(TurnoService.CrearPropioAsync))!.GetParameters(), p => EsInmediata(p.Name));
        Assert.DoesNotContain(typeof(TurnoController).GetMethod(nameof(TurnoController.CrearPropio))!.GetParameters(), p => EsInmediata(p.Name));
        Assert.DoesNotContain(typeof(NuevoTurnoPropioViewModel).GetProperties(), p => EsInmediata(p.Name));
        // La operación interna conserva el parámetro: sólo ella puede solicitarla.
        Assert.Contains(typeof(TurnoService).GetMethod(nameof(TurnoService.CrearAsync))!.GetParameters(), p => EsInmediata(p.Name));
        Assert.Contains(typeof(CrearTurnoViewModel).GetProperties(), p => EsInmediata(p.Name));
    }

    [Fact]
    public async Task ActorSinPermisos_NoCreaTurnoNiAbreTransaccion_ConAtencionInmediata()
    {
        using var conn = new FormulariosMutacionesTests.SoloLecturaVacia();
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(conn).Options);
        var permisos = new PermisoService(db);
        var servicio = new TurnoService(db, null!, permisos, null!, null!, null!);
        var resultado = await servicio.CrearAsync(1, 1, TipoTurno.Diagnostico, null, "Prueba", 7, null, atencionInmediata: true);
        Assert.False(resultado.Exitoso);
        Assert.Equal("No posee permisos para crear turnos.", resultado.Mensaje);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Null(db.Database.CurrentTransaction);
    }

    [Fact]
    public async Task ClienteSinPermiso_NoCreaTurnoPropio()
    {
        using var conn = new FormulariosMutacionesTests.SoloLecturaVacia();
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(conn).Options);
        var servicio = new TurnoService(db, null!, new PermisoService(db), null!, null!, null!);
        var resultado = await servicio.CrearPropioAsync(7, 1, TipoTurno.Diagnostico, null, "Prueba");
        Assert.False(resultado.Exitoso);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Null(db.Database.CurrentTransaction);
    }
}
