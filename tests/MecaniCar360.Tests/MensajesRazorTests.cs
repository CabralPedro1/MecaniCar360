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

public class MensajesRazorTests
{
    [Theory]
    [InlineData("Auditoria", false)]
    [InlineData("Auditoria", true)]
    [InlineData("AuditoriaDetalle", false)]
    [InlineData("AuditoriaDetalle", true)]
    [InlineData("ConfiguracionAgenda", false)]
    [InlineData("ConfiguracionAgenda", true)]
    [InlineData("SeguridadCliente", false)]
    [InlineData("SeguridadCliente", true)]
    [InlineData("PortalCliente", false)]
    [InlineData("PortalCliente", true)]
    public async Task RenderizaVistaYParcialCompartido_SinSql(string controller, bool mensajes)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = typeof(RegistroClienteController).Assembly.GetName().Name });
        builder.Services.AddControllersWithViews().AddApplicationPart(typeof(RegistroClienteController).Assembly);
        await using var app = builder.Build(); // No iniciar Program, host, worker ni SQL.
        using var scope = app.Services.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Request.Scheme = "https"; http.Request.Host = new HostString("localhost");
        var route = new RouteData(); route.Values["controller"] = controller; route.Values["action"] = "Index";
        route.Routers.Add(new TestRouter());
        var action = new ActionContext(http, route, new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        var path = controller == "Auditoria" ? "/Views/Auditoria/Index.cshtml" : controller == "AuditoriaDetalle" ? "/Views/Auditoria/Detalle.cshtml" : controller == "PortalCliente" ? "/Views/PortalCliente/_Mensajes.cshtml" :
            controller == "ConfiguracionAgenda" ? "/Views/ConfiguracionAgenda/Index.cshtml" : "/Views/SeguridadCliente/Cuenta.cshtml";
        var view = scope.ServiceProvider.GetRequiredService<ICompositeViewEngine>().GetView(null, path, false);
        Assert.True(view.Success, string.Join(",", view.SearchedLocations ?? Array.Empty<string>()));
        object model = controller == "Auditoria" ? new AuditoriaPaginaViewModel { Total=mensajes?26:0, Registros=mensajes ? new() { new AuditoriaConsultaViewModel { Id=42, Accion="<script>prueba</script>" } } : new() } :
            controller == "AuditoriaDetalle" ? new AuditoriaConsultaViewModel { Id=42,Descripcion="<script>prueba</script>" } : controller == "ConfiguracionAgenda" ? new ConfiguracionAgendaViewModel() : new PresentacionCuenta("Prueba", true, false, false, true, true);
        var data = new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()) { Model = model };
        var temp = new TempDataDictionary(http, new MemoryTempData());
        if (mensajes) { temp["Ok"] = "OK <script>prueba</script>"; temp["Error"] = "ERROR <script>prueba</script>"; }
        using var writer = new StringWriter();
        // Renderizar el cuerpo real sin _ViewStart: el layout tiene servicios que consultan SQL.
        await view.View.RenderAsync(new ViewContext(action, view.View, data, temp, writer, new HtmlHelperOptions()));
        var html = writer.ToString();
        if (controller.StartsWith("Auditoria"))
        {
            Assert.DoesNotContain("<script>",html);
            if (controller == "AuditoriaDetalle" || mensajes) Assert.Contains("&lt;script&gt;",html);
            if (controller == "Auditoria" && !mensajes) Assert.Contains("No hay registros",html);
            if (controller == "Auditoria" && mensajes) { Assert.Contains("Páginas de auditoría", System.Net.WebUtility.HtmlDecode(html)); Assert.Contains("Ver detalle",html); }
            return;
        }
        if (mensajes) {
            Assert.Contains("role=\"status\"", html); Assert.Contains("role=\"alert\"", html);
            Assert.Contains("&lt;script&gt;", html); Assert.DoesNotContain("<script>", html);
            Assert.Equal(1, html.Split("alert-success").Length - 1);
        } else { Assert.DoesNotContain("alert-success", html); Assert.DoesNotContain("alert-danger", html); }
        if (controller != "PortalCliente") Assert.Contains("__RequestVerificationToken", html);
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
