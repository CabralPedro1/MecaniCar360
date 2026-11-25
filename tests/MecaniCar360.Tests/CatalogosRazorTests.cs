using MecaniCar360.Controllers;
using MecaniCar360.Services;
using MecaniCar360.Data;
using Microsoft.EntityFrameworkCore;
using MecaniCar360.Helpers;
using MecaniCar360.Models;
using MecaniCar360.Models.ViewModels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MecaniCar360.Tests;
public class CatalogosRazorTests
{
    [Theory]
    [InlineData("Vehiculo/Crear", 0)] [InlineData("Vehiculo/Crear", 1)] [InlineData("Vehiculo/Crear", 2)]
    [InlineData("Vehiculo/Editar", 0)] [InlineData("Vehiculo/Editar", 1)] [InlineData("Vehiculo/Editar", 2)]
    [InlineData("PortalCliente/NuevoVehiculo", 0)] [InlineData("PortalCliente/NuevoVehiculo", 1)] [InlineData("PortalCliente/NuevoVehiculo", 2)]
    public async Task FormulariosReales_ConservanPrefijosYReferencias(string ruta, int variante)
    {
        var v = Vehiculo(variante);
        var portal = ruta.StartsWith("PortalCliente");
        object modelo = portal ? new VehiculoPropioNuevoViewModel { MarcaId = v.MarcaId, ModeloId = v.ModeloId, MarcaManual = v.MarcaManual, ModeloManual = v.ModeloManual }
            : new VehiculoViewModel { PersonaId = 7, Vehiculo = v };
        var html = await Renderizar(ruta, modelo);
        var prefijo = portal ? "" : "Vehiculo.";
        foreach (var campo in new[] { "MarcaId", "ModeloId", "MarcaManual", "ModeloManual" }) Assert.Contains($"name=\"{prefijo}{campo}\"", html);
        Assert.Contains("Otra marca", html); Assert.Contains("Otro modelo", html);
        if (variante > 0) Assert.Contains("Modelo manual", html);
        if (variante == 2) { Assert.Contains("Marca &lt;manual&gt;", html); Assert.DoesNotContain("Marca <manual>", html); }
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public async Task ConsultaClienteYSnapshotRecepcion_ResuelvenAmbosOrigenes(int variante)
    {
        var v = Vehiculo(variante);
        var descripcion = ReferenciaVehiculo.DescripcionRecepcion(v);
        Assert.Equal(variante == 0 ? "Marca catálogo Modelo catálogo 2026" : variante == 1 ? "Marca catálogo Modelo manual 2026" : "Marca <manual> Modelo manual 2026", descripcion);
        var ingreso = new IngresoVehiculo { VehiculoDescripcionSnapshot = descripcion };
        v.MarcaManual = "Cambio posterior"; // El snapshot ya no depende del vehículo.
        Assert.Equal(descripcion, ingreso.VehiculoDescripcionSnapshot);
        var html = await Renderizar("PortalCliente/Vehiculo", Vehiculo(variante));
        Assert.Contains(variante == 0 ? "Modelo catálogo" : "Modelo manual", html);
        Assert.Contains("ReferenciaVehiculo.DescripcionRecepcion(vehiculo)", CalificacionEntregaTests.Fuente("Services/IngresoVehiculoService.cs"));
    }

    private static Vehiculo Vehiculo(int tipo) => new() { Id = 1, Patente = "TEST123", Anio = 2026,
        MarcaId = tipo == 2 ? null : 1, ModeloId = tipo == 0 ? 2 : null,
        Marca = tipo == 2 ? null : new Marca { Id = 1, Nombre = "Marca catálogo" },
        Modelo = tipo == 0 ? new Modelo { Id = 2, MarcaId = 1, Nombre = "Modelo catálogo" } : null,
        MarcaManual = tipo == 2 ? "Marca <manual>" : null, ModeloManual = tipo == 0 ? null : "Modelo manual" };

    private static async Task<string> Renderizar(string ruta, object modelo)
    {
        using var conexion = new FormulariosMutacionesTests.SoloLecturaVacia();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = typeof(VehiculoController).Assembly.GetName().Name });
        builder.Services.AddControllersWithViews().AddApplicationPart(typeof(VehiculoController).Assembly);
        builder.Services.AddDbContext<MecaniCarContext>(o => o.UseSqlServer(conexion));
        builder.Services.AddScoped<PermisoService>();
        await using var app = builder.Build(); // Sin iniciar la aplicación ni SQL.
        using var scope = app.Services.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Request.Scheme = "https"; http.Request.Host = new HostString("localhost");
        var route = new RouteData(); route.Values["controller"] = ruta.Split('/')[0]; route.Values["action"] = ruta.Split('/')[1]; route.Routers.Add(new Router());
        var action = new ActionContext(http, route, new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        var view = scope.ServiceProvider.GetRequiredService<ICompositeViewEngine>().GetView(null, "/Views/" + ruta + ".cshtml", false);
        Assert.True(view.Success);
        var data = new ViewDataDictionary(scope.ServiceProvider.GetRequiredService<IModelMetadataProvider>(), new ModelStateDictionary()) { Model = modelo };
        data["Marcas"] = new[] { new SelectListItem("Marca catálogo", "1") };
        data["Modelos"] = new[] { new SelectListItem("Modelo catálogo", "2") };
        using var writer = new StringWriter();
        await view.View.RenderAsync(new ViewContext(action, view.View, data, new TempDataDictionary(http, new TempData()), writer, new HtmlHelperOptions()));
        return writer.ToString().Replace("&#xE1;", "á");
    }
    private sealed class Router : IRouter {
        public Task RouteAsync(RouteContext c) => Task.CompletedTask;
        public VirtualPathData GetVirtualPath(VirtualPathContext c) => new(this, $"/{c.Values["controller"]}/{c.Values["action"]}");
    }
    private sealed class TempData : ITempDataProvider {
        public IDictionary<string, object> LoadTempData(HttpContext c) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext c, IDictionary<string, object> v) { }
    }
}
