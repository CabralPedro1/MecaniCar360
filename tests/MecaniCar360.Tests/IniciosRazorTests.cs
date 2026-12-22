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

public class IniciosRazorTests
{
    [Theory]
    [InlineData("Admin", "vacio")]
    [InlineData("Caja", "vacio")]
    [InlineData("Mecanico", "vacio")]
    [InlineData("Stock", "vacio")]
    [InlineData("Cliente", "vacio")]
    [InlineData("Cliente", "datos")]
    [InlineData("Cliente", "orden")]
    [InlineData("Mecanico", "orden")]
    [InlineData("Mecanico", "sinDetalle")]
    [InlineData("Caja", "orden")]
    [InlineData("Caja", "denegado")]
    [InlineData("Admin", "fallo")]
    public async Task RenderizaInicioConNotificacionesPropias(string perfil, string estado)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = typeof(RegistroClienteController).Assembly.GetName().Name });
        builder.Services.AddControllersWithViews().AddApplicationPart(typeof(RegistroClienteController).Assembly);
        var probarOrden = estado is "orden" or "sinDetalle";
        var lector = new Lector(probarOrden ? "datos" : estado);
        builder.Services.AddSingleton<INotificacionesInicio>(lector);
        await using var app = builder.Build(); // No iniciar Program, host, worker ni SQL.
        using var scope = app.Services.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Request.Scheme = "https"; http.Request.Host = new HostString("localhost");
        http.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            new[] { new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, "17") }, "Prueba"));
        http.Request.QueryString = new QueryString("?usuarioId=99&personaId=99");
        var route = new RouteData(); route.Values["controller"] = "Inicio"; route.Values["action"] = "Index";
        route.Routers.Add(new TestRouter());
        var action = new ActionContext(http, route, new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        var path = perfil == "Cliente" ? "/Views/PortalCliente/Index.cshtml" : "/Views/Inicio/Operativo.cshtml";
        var view = scope.ServiceProvider.GetRequiredService<ICompositeViewEngine>().GetView(null, path, false);
        Assert.True(view.Success, string.Join(",", view.SearchedLocations ?? Array.Empty<string>()));
        var model = new InicioOperativoViewModel { Titulo = perfil, EsCaja = perfil == "Caja",
            VerTurnos = perfil == "Caja", VerOrdenes = perfil == "Mecanico", VerExistencias = perfil == "Stock" };
        if (probarOrden)
        {
            model.EsPortal = perfil == "Cliente";
            model.VerOrdenes = true;
            model.VerDetalle = estado == "orden";
            model.Ordenes.Add(new()
            {
                Id = 418,
                IngresoVehiculo = new() { Vehiculo = new() { Patente = "AA123BB" } }
            });
            if (perfil == "Mecanico") model.Pendientes = new();
        }
        var data = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()) { Model = model };
        var temp = new TempDataDictionary(http, new MemoryTempData());
        using var writer = new StringWriter();
        // Renderizar el cuerpo real sin _ViewStart: el layout tiene servicios que consultan SQL.
        await view.View.RenderAsync(new ViewContext(action, view.View, data, temp, writer, new HtmlHelperOptions()));
        var html = writer.ToString();
        if (probarOrden)
        {
            Assert.Contains("AA123BB", html);
            Assert.Equal(perfil == "Mecanico", html.Contains("Pendientes libres"));
            Assert.Equal(perfil == "Cliente", html.Contains("href=\"/PortalCliente/Orden\""));
            Assert.Equal(perfil != "Cliente" && model.VerDetalle, html.Contains("href=\"/OrdenTrabajo/Detalle\""));
        }
        Assert.Equal(17, lector.Actor);
        Assert.Contains("Mis notificaciones", html);
        Assert.DoesNotContain("<table", html);
        Assert.DoesNotContain("Tareas operativas", html);
        Assert.Contains("<h1>", html);
        Assert.Equal(estado == "vacio", System.Net.WebUtility.HtmlDecode(html).Contains("No tenés notificaciones"));
        if (estado == "datos") { Assert.Contains("Propia 17", html); Assert.DoesNotContain("Ajena", html); Assert.DoesNotContain("<script>", html); }
        if (estado is "denegado" or "fallo") { Assert.Contains("role=\"alert\"", html); Assert.DoesNotContain("secreto", html); }
    }
    [Fact]
    public void ConsultaReal_AislaDestinatarios()
    {
        var metodo = typeof(NotificacionService).GetMethod("Propias", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var datos = new[] { new MecaniCar360.Models.Notificacion { Id = 1, PersonaId = 17 },
            new MecaniCar360.Models.Notificacion { Id = 2, PersonaId = 99 } }.AsQueryable();
        foreach (var persona in new[] { 17, 99 }) {
            var consulta = (IQueryable<MecaniCar360.Models.Notificacion>)metodo.Invoke(null, new object[] { datos, persona })!;
            Assert.Equal(persona, Assert.Single(consulta).PersonaId);
        }
    }

    private sealed class Lector(string estado) : INotificacionesInicio
    {
        public int Actor { get; private set; }
        public Task<MecaniCar360.Models.DTOs.ServiceResult<List<MecaniCar360.Models.Notificacion>>> ObtenerAsync(int usuarioId)
        {
            Actor = usuarioId;
            if (estado == "fallo") throw new InvalidOperationException("secreto");
            return Task.FromResult(estado == "denegado"
                ? MecaniCar360.Models.DTOs.ServiceResult<List<MecaniCar360.Models.Notificacion>>.Error("secreto")
                : MecaniCar360.Models.DTOs.ServiceResult<List<MecaniCar360.Models.Notificacion>>.Ok(estado == "datos"
                    ? new() { new() { Id = 1, Titulo = "Propia " + usuarioId, Mensaje = "<script>prueba</script>", Fecha = new DateTime(2026, 11, 19) } } : new()));
        }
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
