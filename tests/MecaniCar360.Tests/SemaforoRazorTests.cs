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

public class SemaforoRazorTests
{
    [Theory]
    [InlineData("Verde", 0)] [InlineData("Amarillo", 2)] [InlineData("Rojo", 3)]
    [InlineData("Terminal", 0)] [InlineData("Desconocido", 0)]
    public async Task IndicadorAccesibleSinSql(string estado, int dias)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = typeof(RegistroClienteController).Assembly.GetName().Name });
        builder.Services.AddControllersWithViews().AddApplicationPart(typeof(RegistroClienteController).Assembly);
        builder.Services.AddSingleton<TimeProvider>(new Reloj());
        await using var app = builder.Build(); // No iniciar Program, host, worker ni SQL.
        using var scope = app.Services.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Request.Scheme = "https"; http.Request.Host = new HostString("localhost");
        var route = new RouteData(); route.Values["controller"] = "OrdenTrabajo"; route.Values["action"] = "Index";
        route.Routers.Add(new TestRouter());
        var action = new ActionContext(http, route, new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        var path = "/Views/Shared/_SemaforoOrden.cshtml";
        var view = scope.ServiceProvider.GetRequiredService<ICompositeViewEngine>().GetView(null, path, false);
        Assert.True(view.Success, string.Join(",", view.SearchedLocations ?? Array.Empty<string>()));
        var model = SemaforoOrdenTests.Orden(MecaniCar360.Models.Enums.EstadoOrden.Diagnostico, new DateTime(2026,11,10).AddDays(-dias));
        if (estado == "Terminal") model.EstadoActual = MecaniCar360.Models.Enums.EstadoOrden.Finalizado;
        if (estado == "Desconocido") model.HistorialEstados.Clear();
        var data = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()) { Model = model };
        var temp = new TempDataDictionary(http, new MemoryTempData());
        using var writer = new StringWriter();
        // Renderizar el cuerpo real sin _ViewStart: el layout tiene servicios que consultan SQL.
        await view.View.RenderAsync(new ViewContext(action, view.View, data, temp, writer, new HtmlHelperOptions()));
        var html = writer.ToString();
        html = System.Net.WebUtility.HtmlDecode(html);
        if (estado == "Terminal") Assert.True(string.IsNullOrWhiteSpace(html));
        else if (estado == "Desconocido") { Assert.Contains("Antigüedad no disponible", html); Assert.DoesNotContain("badge", html); }
        else { Assert.Contains(estado, html); Assert.Contains($"{dias} días en este estado", html); Assert.Contains("Desde", html); }
    }
    private sealed class Reloj : TimeProvider {
        public override DateTimeOffset GetUtcNow() => new(2026,11,10,0,0,0,TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
    // Sólo generación de enlaces en el contexto sintético; Razor y TagHelpers son reales.
    private sealed class TestRouter : IRouter
    {
        public Task RouteAsync(RouteContext context) => Task.CompletedTask;
        public VirtualPathData GetVirtualPath(VirtualPathContext context) =>
            new(this, $"/{context.Values["controller"]}/{context.Values["action"]}");
    }
    private sealed class MemoryTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
}
