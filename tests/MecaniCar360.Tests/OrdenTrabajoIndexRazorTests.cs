using MecaniCar360.Controllers;
using MecaniCar360.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MecaniCar360.Tests;

public class OrdenTrabajoIndexRazorTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(null, false)]
    [InlineData(true, true, true)]
    public async Task PendientesLibresDependeDeLaHabilitacionYNoDeLaCantidadDeOrdenes(
        bool? habilitado, bool conOrdenes, bool detalle = false)
    {
        var assembly = typeof(OrdenTrabajoController).Assembly;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = assembly.GetName().Name });
        builder.Services.AddControllersWithViews().AddApplicationPart(assembly);
        var reloj = new Reloj();
        builder.Services.AddSingleton<TimeProvider>(reloj);
        await using var app = builder.Build();
        using var scope = app.Services.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var route = new RouteData();
        route.Values["controller"] = "OrdenTrabajo";
        route.Values["action"] = "Index";
        route.Routers.Add(new Router());
        var action = new ActionContext(http, route, new ActionDescriptor());
        var view = http.RequestServices.GetRequiredService<ICompositeViewEngine>()
            .GetView(null, "/Views/OrdenTrabajo/Index.cshtml", false);
        Assert.True(view.Success);

        var ordenes = new List<OrdenTrabajo>();
        if (conOrdenes)
        {
            var orden = SemaforoOrdenTests.Orden(Models.Enums.EstadoOrden.Diagnostico, reloj.GetLocalNow().Date.AddDays(-4));
            orden.IngresoVehiculo = new() { Turno = new() { Cliente = new() }, Vehiculo = new() };
            ordenes.Add(orden);
        }
        var data = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()) { Model = ordenes };
        data["VerDetalle"] = detalle;
        if (habilitado.HasValue)
            data["EsMecanicoConsultable"] = habilitado.Value;

        using var writer = new StringWriter();
        var temp = new TempDataDictionary(http, new TempData());
        await view.View.RenderAsync(new ViewContext(action, view.View, data, temp, writer, new HtmlHelperOptions()));
        var html = System.Net.WebUtility.HtmlDecode(writer.ToString());

        Assert.Equal(habilitado == true, html.Contains("href=\"/OrdenTrabajo/Pendientes\""));
        Assert.Equal(conOrdenes, html.Contains("<details id=\"ot-1\""));
        Assert.Equal(conOrdenes, html.Contains("data-group=\"activas\""));
        if (conOrdenes)
        {
            var resumen = html[html.IndexOf("<summary", StringComparison.Ordinal)..html.IndexOf("</summary>", StringComparison.Ordinal)];
            Assert.Contains("Rojo · 4 días en este estado", resumen);
            Assert.Contains("bg-danger", resumen);
        }
        Assert.Equal(conOrdenes && detalle, html.Contains("href=\"/OrdenTrabajo/Detalle\""));
        Assert.DoesNotContain("TomarOrden", html);
        Assert.DoesNotContain("MecanicosDisponibles", html);
        Assert.Equal(!conOrdenes, html.Contains("No hay órdenes de trabajo para mostrar."));
    }

    private sealed class Reloj : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class Router : IRouter
    {
        public Task RouteAsync(RouteContext context) => Task.CompletedTask;
        public VirtualPathData GetVirtualPath(VirtualPathContext context) =>
            new(this, $"/{context.Values["controller"] ?? context.AmbientValues["controller"]}/{context.Values["action"]}");
    }

    private sealed class TempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
}
