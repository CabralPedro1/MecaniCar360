using System.Security.Claims;
using MecaniCar360.Controllers;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Xunit;
using MecaniCar360.Data;
using L = MecaniCar360.Services.PresupuestoService.LineaAlcance;

namespace MecaniCar360.Tests;

// Regresiones de la revisión del PR #7: alcance durante la reparación, precios por línea y validación del cierre.
public class RegresionPrRevisionTests
{
    private static L Rep(int repuesto, int cantidad, decimal precio) => new(repuesto, "Repuesto", cantidad, precio);
    private static L Trab(string d, int cantidad, decimal precio) => new(null, d, cantidad, precio);

    [Fact]
    public void Alcance_QuitarUnTrabajoOReducirCantidadOPrecioNoLoConserva()
    {
        var aprobado = new[] { Trab("Frenos", 1, 100m), Trab("Alineación", 1, 80m) };
        Assert.False(PresupuestoService.ConservaAlcance(aprobado, new[] { Trab("Frenos", 1, 100m) }));
        Assert.False(PresupuestoService.ConservaAlcance(aprobado, new[] { Trab("Frenos", 1, 90m), Trab("Alineación", 1, 80m) }));
        Assert.False(PresupuestoService.ConservaAlcance(new[] { Rep(1, 2, 50m) }, new[] { Rep(1, 1, 50m) }));
        Assert.True(PresupuestoService.ConservaAlcance(aprobado, aprobado.Append(Trab("Extra", 1, 10m))));
        Assert.True(PresupuestoService.ConservaAlcance(new[] { Rep(1, 1, 50m) }, new[] { Rep(1, 3, 60m) }));
    }

    [Fact]
    public void Alcance_MismoRepuestoConPreciosDistintosSeComparaPorUnidad()
    {
        var aprobado = new[] { Rep(7, 1, 100m), Rep(7, 1, 150m) };
        Assert.True(PresupuestoService.ConservaAlcance(aprobado, new[] { Rep(7, 1, 150m), Rep(7, 1, 100m) }));      // sin cambios (el orden no importa)
        Assert.True(PresupuestoService.ConservaAlcance(aprobado, new[] { Rep(7, 2, 150m) }));                         // más caro: conserva
        Assert.True(PresupuestoService.ConservaAlcance(aprobado, aprobado.Append(Rep(7, 1, 10m))));                 // ampliación a otro precio
        Assert.False(PresupuestoService.ConservaAlcance(aprobado, new[] { Rep(7, 2, 100m) }));                        // baja la unidad de $150
        Assert.False(PresupuestoService.ConservaAlcance(aprobado, new[] { Rep(7, 1, 150m) }));                        // quita una unidad
    }

    private sealed class CierreEspia() : CierreOrdenService(null!, null!, null!, null!, null!, null!)
    {
        public int Cierres;
        public override Task<ServiceResult> CerrarAsync(CerrarOrdenRequest solicitud, int usuarioId)
        { Cierres++; return Task.FromResult(ServiceResult.Ok()); }
        public override Task<ServiceResult<CierreOrdenFormulario>> ObtenerFormularioAsync(int ordenTrabajoId, int usuarioId) =>
            Task.FromResult(ServiceResult<CierreOrdenFormulario>.Ok(new CierreOrdenFormulario { OrdenTrabajoId = ordenTrabajoId }));
    }

    [Fact]
    public async Task Cerrar_ModelStateInvalidoNoInvocaAlServicioYConservaLoIngresado()
    {
        using var connection = new FormulariosMutacionesTests.SoloLecturaVacia();
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(connection).Options);
        var servicio = new CierreEspia();
        var controller = new OrdenTrabajoController(null!, new PermisoService(db), servicio)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, "7") }, "Test")) } }
        };
        controller.ModelState.AddModelError("Utilizadas[3]", "Valor inválido");
        var solicitud = new CerrarOrdenRequest { OrdenTrabajoId = 5, Motivo = MotivoCierreOrden.Otro, Detalle = "Detalle ingresado",
            Utilizadas = { [3] = null } };
        var resultado = await controller.Cerrar(solicitud);
        var vista = Assert.IsType<ViewResult>(resultado);
        Assert.Equal(0, servicio.Cierres);
        Assert.Same(solicitud, vista.ViewData["Solicitud"]);
        Assert.False(controller.ModelState.IsValid);
    }
}
