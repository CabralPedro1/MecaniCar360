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

public class AuditoriaRazorTests
{
    [Theory]
    [InlineData("Index")] [InlineData("Sesiones")] [InlineData("Sesion")] [InlineData("Detalle")]
    public async Task RenderizaVistasRealesConDetalleSeguroYFiltros(string vista)
    {
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName=typeof(AuditoriaController).Assembly.GetName().Name });
        builder.Services.AddControllersWithViews().AddApplicationPart(typeof(AuditoriaController).Assembly);
        await using var app=builder.Build();
        using var scope=app.Services.CreateScope();
        var http=new DefaultHttpContext {RequestServices=scope.ServiceProvider};
        http.Request.Scheme="https";http.Request.Host=new HostString("localhost");
        var route=new RouteData();route.Values["controller"]="Auditoria";route.Values["action"]=vista;route.Routers.Add(new TestRouter());
        var action=new ActionContext(http,route,new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        var view=scope.ServiceProvider.GetRequiredService<ICompositeViewEngine>().GetView(null,$"/Views/Auditoria/{vista}.cshtml",false);
        Assert.True(view.Success,string.Join(",",view.SearchedLocations??Array.Empty<string>()));
        var id=Guid.NewGuid();var evento=new AuditoriaConsultaViewModel {Id=42,UsuarioId=7,Actor="Operador",FechaUtc=DateTime.UtcNow,
            Accion="ORDEN_TOMADA",Entidad="OrdenTrabajo",EntidadId=15,Descripcion="<script>privado</script>",Resultado="Exito",SesionAuditoriaId=id};
        var sesion=new SesionAuditoriaConsulta {Id=id,UsuarioId=7,Usuario="Operador",RolesInicio="MECANICO",InicioUtc=DateTime.UtcNow};
        object model=vista switch {
            "Index"=>new AuditoriaPaginaViewModel {Registros=new(){evento},Total=26,Filtro=new(){UsuarioId=7,Accion="ORDEN_TOMADA"}},
            "Sesiones"=>new SesionesAuditoriaPagina {Sesiones=new(){sesion},Total=26,Filtro=new(){UsuarioId=7,Accion="ORDEN_TOMADA"}},
            "Sesion"=>new SesionAuditoriaDetalle {Sesion=sesion,Eventos=new(){evento},Total=26,Pagina=1},
            _=>evento };
        var data=new ViewDataDictionary(new EmptyModelMetadataProvider(),new ModelStateDictionary()){Model=model};
        using var writer=new StringWriter();
        await view.View.RenderAsync(new ViewContext(action,view.View,data,new TempDataDictionary(http,new MemoryTempData()),writer,new HtmlHelperOptions()));
        var html=System.Net.WebUtility.HtmlDecode(writer.ToString());
        Assert.Contains("Por sesión",html);Assert.Contains("Por operación",html);Assert.Contains("Operador",html);
        Assert.DoesNotContain("<script>",writer.ToString());
        if(vista is "Index" or "Sesiones") {Assert.Contains("method=\"get\"",html);Assert.Contains("name=\"Accion\"",html);}
        if(vista is "Detalle" or "Sesion") Assert.Contains("UTC",html);
    }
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
