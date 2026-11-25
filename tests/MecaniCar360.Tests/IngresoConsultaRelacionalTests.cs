using System.Reflection;
using System.Security.Claims;
using MecaniCar360.Controllers;
using MecaniCar360.Models.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MecaniCar360.Tests;

public class IngresoConsultaRelacionalTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(42)]
    public async Task ConsultaReal_TraduceYEjecutaConProveedorSqlServer(int clienteId)
    {
        // Proveedor relacional real; transporte ADO.NET en memoria, sin abrir SQL Server.
        using var conexion = new FormulariosMutacionesTests.SoloLecturaVacia();
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>()
            .UseSqlServer(conexion).Options);
        var servicio = new IngresoVehiculoService(db, new PermisoService(db), null!);
        var metodo = typeof(IngresoVehiculoService).GetMethod("VehiculosParaRegistro", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var consulta = (IQueryable<Vehiculo>)metodo.Invoke(servicio, new object[] { clienteId })!;
        var sql = consulta.ToQueryString();
        Assert.Contains("EXISTS", sql);
        Assert.Contains("[PersonaId] =", sql);
        Assert.Contains("[FechaHasta] IS NULL", sql);
        Assert.Contains("[Activo] = CAST(1 AS bit)", sql);
        Assert.Contains("JOIN [Marcas]", sql);
        Assert.Contains("JOIN [Modelos]", sql);
        Assert.Contains("ORDER BY", sql);
        Assert.Empty(await consulta.ToListAsync());
        Assert.Equal(1, conexion.Reads);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task ProyeccionAnterior_ReproduceErrorAntesDeEnviarComando()
    {
        using var conexion = new FormulariosMutacionesTests.SoloLecturaVacia();
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>()
            .UseSqlServer(conexion).Options);
        var anterior = db.DominiosVehiculares.AsNoTracking()
            .Where(d => d.PersonaId == 1 && d.FechaHasta == null && d.Vehiculo.Activo)
            .Select(d => d.Vehiculo).Include(v => v.Marca).Include(v => v.Modelo);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => anterior.ToListAsync());
        Assert.Contains("Include", error.Message);
        Assert.Equal(0, conexion.Reads);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Post_ConservaValidacionYRechazaActorNoHabilitado(bool errorBinding)
    {
        using var conexion = new FormulariosMutacionesTests.SoloLecturaVacia();
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(conexion).Options);
        var controller = new IngresoVehiculoController(new IngresoVehiculoService(db, new PermisoService(db), null!));
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "7") }, "Test")) } };
        var model = new RegistrarIngresoViewModel { TurnoId = 1, VehiculoId = 3 };
        if (errorBinding) controller.ModelState.AddModelError("Kilometraje", "Valor invalido");
        var vista = Assert.IsType<ViewResult>(await controller.Registrar(model));
        Assert.Same(model, vista.Model);
        Assert.False(controller.ModelState.IsValid);
        if (errorBinding) Assert.Equal("Valor invalido", controller.ModelState["Kilometraje"]!.Errors.Single().ErrorMessage);
        else Assert.Contains(controller.ModelState.Values.SelectMany(v => v.Errors), e => e.ErrorMessage.Contains("permisos"));
        var post = typeof(IngresoVehiculoController).GetMethod("Registrar", new[] { typeof(RegistrarIngresoViewModel) })!;
        Assert.NotNull(post.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        Assert.True(conexion.Reads > 0);
    }
}
