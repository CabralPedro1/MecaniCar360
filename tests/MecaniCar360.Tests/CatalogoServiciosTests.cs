using System.Reflection;
using MecaniCar360.Attributes;
using MecaniCar360.Controllers;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MecaniCar360.Tests;

// Sin SQL: reglas del catálogo, autorización, esquema y desplegable. La reserva completa requiere una base aislada.
public class CatalogoServiciosTests
{
    [Theory]
    [InlineData("Cambio de aceite", "45000", true)]
    [InlineData("Cambio de aceite", "0.01", true)]
    [InlineData("Cambio de aceite", "0", false)]
    [InlineData("Cambio de aceite", "-1", false)]
    [InlineData("Cambio de aceite", "10.555", false)]
    [InlineData("Cambio de aceite", "1000000000", false)]
    [InlineData("Cambio de aceite", null, false)]
    [InlineData("   ", "100", false)]
    public void Validar_ExigeNombreYPrecioPositivoConDosDecimales(string nombre, string? precio, bool valido)
    {
        var datos = new ServicioEdicionViewModel
        {
            Nombre = nombre,
            Precio = precio == null ? null : decimal.Parse(precio, System.Globalization.CultureInfo.InvariantCulture)
        };
        Assert.Equal(valido, CatalogoServiciosService.Validar(datos) == null);
    }

    [Theory]
    [InlineData(TipoTurno.Servicio, null, true)]
    [InlineData(TipoTurno.Servicio, 3, false)]
    [InlineData(TipoTurno.Diagnostico, null, false)]
    public void ElClienteDebeElegirServicio_SoloEnTurnosDeServicio(TipoTurno tipo, int? servicio, bool falta) =>
        Assert.Equal(falta, TurnoService.FaltaServicioDelCliente(tipo, servicio));

    [Fact]
    public void Presupuesto_ParteDelServicioAlPrecioReservado_AunqueElCatalogoCambie()
    {
        var servicio = new Servicio { Id = 4, Nombre = "Cambio de aceite", Precio = 60000m };
        var turno = new Turno { Tipo = TipoTurno.Servicio, ServicioId = 4, Servicio = servicio, ServicioNombre = "Cambio de aceite", ServicioPrecio = 45000m };
        var presupuesto = PresupuestoService.BorradorInicial(new OrdenTrabajo { Id = 8, IngresoVehiculo = new IngresoVehiculo { Turno = turno } });
        var item = Assert.Single(presupuesto.Items);
        Assert.Equal("Cambio de aceite", item.Descripcion);
        Assert.Equal(1, item.Cantidad);
        Assert.Equal(45000m, item.PrecioUnitario);
        Assert.Null(item.RepuestoId);
        Assert.Equal(45000m, presupuesto.Total);
        Assert.Equal(EstadoPresupuesto.Borrador, presupuesto.Estado);
    }

    [Fact]
    public void Presupuesto_SinServicioElegido_SigueVacio()
    {
        var presupuesto = PresupuestoService.BorradorInicial(new OrdenTrabajo { Id = 8, IngresoVehiculo = new IngresoVehiculo { Turno = new Turno() } });
        Assert.Empty(presupuesto.Items);
        Assert.Equal(0m, presupuesto.Total);
    }

    [Fact]
    public async Task ActorSinPermiso_NoConsultaNiModificaElCatalogo()
    {
        using var conn = new FormulariosMutacionesTests.SoloLecturaVacia();
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(conn).Options);
        var catalogo = new CatalogoServiciosService(db, new PermisoService(db), null!);
        var datos = new ServicioEdicionViewModel { Id = 1, Nombre = "Frenos", Precio = 10m };
        Assert.False((await catalogo.ObtenerTodosAsync(7)).Exitoso);
        foreach (var r in new[] { await catalogo.CrearAsync(datos, 7), await catalogo.EditarAsync(datos, 7), await catalogo.CambiarEstadoAsync(1, 7) })
        {
            Assert.False(r.Exitoso);
            Assert.Equal("Acceso denegado.", r.Mensaje);
        }
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.Null(db.Database.CurrentTransaction);
    }

    [Fact]
    public void Controlador_TodasLasAccionesExigenPermiso_YLasEscriturasAntiforgery()
    {
        var acciones = typeof(ServicioController).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
        Assert.NotEmpty(acciones);
        Assert.All(acciones, a => Assert.NotEmpty(a.GetCustomAttributes<PermisoAttribute>()));
        Assert.All(acciones.Where(a => a.GetCustomAttribute<HttpPostAttribute>() != null),
            a => Assert.NotNull(a.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>()));
    }

    [Fact]
    public void Migracion_AgregaCatalogoYColumnasOpcionales_SinTocarDatos()
    {
        var up = new MecaniCar360.Migrations.CatalogoServicios().UpOperations;
        Assert.DoesNotContain(up, o => o is SqlOperation or InsertDataOperation or UpdateDataOperation or DeleteDataOperation);
        Assert.Equal("Servicios", Assert.Single(up.OfType<CreateTableOperation>()).Name);
        var columnas = up.OfType<AddColumnOperation>().ToList();
        Assert.Equal(new[] { "ServicioId", "ServicioNombre", "ServicioPrecio" }, columnas.Select(c => c.Name));
        Assert.All(columnas, c => { Assert.Equal("Turnos", c.Table); Assert.True(c.IsNullable); });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Desplegable_MuestraServiciosConPrecio_OAvisaSiNoHay(bool conServicios)
    {
        var servicios = conServicios
            ? new List<Servicio> { new() { Id = 4, Nombre = "Cambio de aceite", Precio = 45000m }, new() { Id = 9, Nombre = "Frenos", Precio = 80000m } }
            : new List<Servicio>();
        var html = await Renderizar(new SelectorServicioViewModel(servicios, 9, true));
        Assert.Contains($"data-tipo=\"{(int)TipoTurno.Servicio}\"", html);
        Assert.Equal(conServicios, html.Contains("name=\"ServicioId\""));
        Assert.Equal(!conServicios, html.Contains("Todavía no hay servicios publicados."));
        if (!conServicios) return;
        Assert.Contains($"Cambio de aceite — $ {45000m:N2}", html);
        Assert.Matches("<option[^>]*value=\"9\"[^>]*selected", html);
        Assert.DoesNotMatch("<option[^>]*value=\"4\"[^>]*selected", html);
    }

    private static async Task<string> Renderizar(SelectorServicioViewModel modelo)
    {
        var assembly = typeof(ServicioController).Assembly;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = assembly.GetName().Name });
        builder.Services.AddControllersWithViews().AddApplicationPart(assembly);
        await using var app = builder.Build(); // No iniciar Program, host ni SQL.
        using var scope = app.Services.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var action = new ActionContext(http, new RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        var view = scope.ServiceProvider.GetRequiredService<ICompositeViewEngine>().GetView(null, "/Views/Shared/_SelectorServicio.cshtml", false);
        Assert.True(view.Success);
        var data = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()) { Model = modelo };
        using var writer = new StringWriter();
        await view.View.RenderAsync(new ViewContext(action, view.View, data,
            new TempDataDictionary(http, new TempData()), writer, new HtmlHelperOptions()));
        return System.Net.WebUtility.HtmlDecode(writer.ToString());
    }

    private sealed class TempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
}
