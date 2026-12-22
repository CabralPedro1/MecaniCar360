using MecaniCar360.Controllers;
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
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MecaniCar360.Tests;

public class MenuInicioRazorTests
{
    [Theory]
    [InlineData("ADMIN", false)]
    [InlineData("CAJA", false)]
    [InlineData("MECANICO", false)]
    [InlineData("STOCK", false)]
    [InlineData("CLIENTE", true)]
    [InlineData("CLIENTE", false)]
    public async Task MenuConservaPermisos(string perfil, bool habilitado)
    {
        var patentes = perfil switch {
            "CAJA" => new[] { "TURNO_VER", "INGRESO_VER", "VEHICULO_VER" },
            "STOCK" => new[] { "PROVEEDOR_VER", "STOCK_MOVIMIENTO_VER" },
            "CLIENTE" => new[] { "CLIENTE_VEHICULO_VER", "CLIENTE_VEHICULO_CREAR", "CLIENTE_TURNO_VER", "CLIENTE_ORDEN_VER", "CLIENTE_PRESUPUESTO_VER", "GARANTIA_VER_PROPIA" },
            _ => Array.Empty<string>() };
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = typeof(RegistroClienteController).Assembly.GetName().Name });
        builder.Services.AddControllersWithViews().AddApplicationPart(typeof(RegistroClienteController).Assembly);
        builder.Services.AddSingleton<PresentacionCuentaService>(new TecnicoFalso(perfil == "MECANICO"));
        builder.Services.AddSingleton(new PermisosVista(_ => Task.FromResult(new PermisosVisuales(perfil == "ADMIN", patentes)), new HttpContextAccessor()));
        await using var app = builder.Build(); // No iniciar Program, host, worker ni SQL.
        using var scope = app.Services.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Request.Scheme = "https"; http.Request.Host = new HostString("localhost");
        http.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(new[] {
            new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, "17") }, "Prueba"));
        var route = new RouteData(); route.Values["controller"] = "Inicio"; route.Values["action"] = "Index";
        route.Routers.Add(new TestRouter());
        var action = new ActionContext(http, route, new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        var path = "/Views/Shared/_Navegacion.cshtml";
        var view = scope.ServiceProvider.GetRequiredService<ICompositeViewEngine>().GetView(null, path, false);
        Assert.True(view.Success, string.Join(",", view.SearchedLocations ?? Array.Empty<string>()));
        object model = habilitado;
        var data = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()) { Model = model };
        var temp = new TempDataDictionary(http, new MemoryTempData());
        using var writer = new StringWriter();
        // Renderizar el cuerpo real sin _ViewStart: el layout tiene servicios que consultan SQL.
        await view.View.RenderAsync(new ViewContext(action, view.View, data, temp, writer, new HtmlHelperOptions()));
        var html = writer.ToString();
        Assert.Equal(perfil is "CAJA" or "ADMIN", html.Contains("/Turno/Agenda"));
        Assert.Equal(perfil is "STOCK" or "ADMIN", html.Contains("/Stock/Movimientos"));
        Assert.DoesNotContain("Personal", html);
        Assert.DoesNotContain("/Notificacion/Index", html);
        Assert.Equal(perfil == "CLIENTE" && habilitado, html.Contains("/PortalCliente/MisVehiculos"));
        Assert.DoesNotContain("<button", html);
    }
    // Sólo generación de enlaces en el contexto sintético; Razor y TagHelpers son reales.
    private sealed class TestRouter : IRouter
    {
        public Task RouteAsync(RouteContext context) => Task.CompletedTask;
        public VirtualPathData GetVirtualPath(VirtualPathContext context) =>
            new(this, $"/{context.Values["controller"]}/{context.Values["action"]}");
    }
    // Sustituye sólo la consulta SQL del rol técnico; el resto del menú es el real.
    private sealed class TecnicoFalso(bool tecnico) : PresentacionCuentaService(null!, null!, null!)
    {
        public override Task<bool> EsTecnicoAsync(int actor) => Task.FromResult(tecnico);
    }
    private sealed class MemoryTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
}
