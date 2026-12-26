using System.Text.RegularExpressions;
using MecaniCar360.Controllers;
using MecaniCar360.Models;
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

// La pantalla ofrece sólo lo que se puede cambiar. La autorización y la validación siguen en el servicio.
public sealed class PermisosIndividualesVistaTests
{
    private static EstadoPermisosPersona Estado(string rol, string[] heredadas, bool admin = false,
        params (string P, EfectoPatente E)[] excepciones) =>
        new(new PermisoService.DetallePermisosPersona(1, 10, true, true, admin, false,
            new[] { new PermisoService.RolVigenteDetalle(1, rol, !admin) },
            heredadas.ToDictionary(h => h, _ => new PermisoService.OrigenPatente(new[] { rol }, new[] { "F" }), StringComparer.OrdinalIgnoreCase),
            excepciones.Select(x => new PermisoService.ExcepcionDetalle(x.P, x.E, "motivo previo valido", DateTime.UtcNow, 1)).ToList(),
            new HashSet<string>(heredadas, StringComparer.OrdinalIgnoreCase), admin ? Array.Empty<string>() : new[] { rol }), "HUELLA",
            Array.Empty<string>(), "Laura Gómez");

    [Fact]
    public void SoloSeListanLosPermisosQueAdmitenUnCambio()
    {
        // STOCK_CREAR se hereda pero no es configurable; ROL_VER y ORDEN_VER no puede tenerlos.
        var vm = PermisosIndividualesController.Construir(Estado("CAJA", new[] { "FACTURA_VER", "FACTURA_CREAR", "STOCK_CREAR" }));
        Assert.Equal(new[] { "CATEGORIA_VER", "FACTURA_CREAR", "FACTURA_VER", "NOTIFICACION_VER", "STOCK_VER" },
            vm.Filas.Select(f => f.Patente).OrderBy(p => p, StringComparer.Ordinal));
        Assert.All(vm.Filas, f => Assert.True(f.PuedePermitir || f.PuedeDenegar));
        Assert.True(vm.Filas.Single(f => f.Patente == "FACTURA_VER").Permitido);
        Assert.False(vm.Filas.Single(f => f.Patente == "STOCK_VER").Permitido);
        Assert.Equal("Laura Gómez", vm.Nombre);
    }

    [Fact]
    public void UnaExcepcionVigenteSiempreSeMuestra_AunqueYaNoSeaAdmisible()
    {
        var vm = PermisosIndividualesController.Construir(Estado("MECANICO", Array.Empty<string>(), false,
            ("STOCK_VER", EfectoPatente.Permitir), ("FACTURA_VER", EfectoPatente.Denegar)));
        Assert.True(vm.Filas.Single(f => f.Patente == "STOCK_VER").SinEfecto);
        Assert.False(vm.Filas.Single(f => f.Patente == "STOCK_VER").Permitido);
        Assert.False(vm.Filas.Single(f => f.Patente == "FACTURA_VER").Permitido);
    }

    [Fact]
    public void QuienNoAdmiteExcepciones_NoRecibeOpciones()
    {
        var vm = PermisosIndividualesController.Construir(Estado("ADMIN", new[] { "FACTURA_VER" }, admin: true));
        Assert.Empty(vm.Filas);
        Assert.NotNull(vm.NoAdmiteExcepciones);
    }

    [Fact]
    public async Task Vista_MarcaLaOpcionVigente_YConservaLosCamposDelEnvio()
    {
        var vm = PermisosIndividualesController.Construir(Estado("CAJA", new[] { "FACTURA_VER", "FACTURA_CREAR" }, false, ("FACTURA_CREAR", EfectoPatente.Denegar)));
        var html = await Renderizar(vm);
        Assert.DoesNotContain("No configurable", html);
        Assert.Contains("Permisos de Laura Gómez", html);
        Assert.Contains("Por su rol: Caja", html);
        var indices = Regex.Matches(html, "name=\"cambios\\[(\\d+)\\]\\.Patente\"").Select(m => int.Parse(m.Groups[1].Value)).ToList();
        Assert.Equal(Enumerable.Range(0, vm.Filas.Count), indices); // MVC exige índices consecutivos
        foreach (var i in indices)
        {
            var marcadas = Regex.Matches(html, $"<input type=\"radio\" name=\"cambios\\[{i}\\]\\.Accion\" value=\"(\\w+)\" checked");
            Assert.Equal(vm.Filas[i].Actual, Assert.Single(marcadas).Groups[1].Value);
        }
    }

    [Fact]
    public async Task Vista_ElResumenSeparaLasConcesionesSinEfecto()
    {
        var html = await Renderizar(PermisosIndividualesController.Construir(Estado("MECANICO", new[] { "STOCK_MOVIMIENTO_VER" }, false,
            ("STOCK_VER", EfectoPatente.Permitir))));
        Assert.Contains("<small>1 de 2 permitidos · 1 sin efecto</small>", html);
        Assert.Single(Regex.Matches(html, "data-sin-efecto=\"si\""));
        Assert.Contains("Concedido, pero sin efecto con sus roles actuales.", html);
    }

    [Theory]
    [InlineData("CAJA", "FACTURA_VER", true, "Denegar", "Acceso efectivo: de No a Sí")]      // quita un bloqueo heredado
    [InlineData("CAJA", "STOCK_VER", false, "Permitir", "Acceso efectivo: de Sí a No")]       // quita una concesión vigente
    [InlineData("MECANICO", "STOCK_VER", false, "Permitir", "Acceso efectivo: sigue en No")]  // quita una concesión sin efecto
    public async Task Confirmacion_MuestraElAccesoEfectivoDeCadaCambio(string rol, string patente, bool hereda, string excepcion, string esperado)
    {
        var detalle = Estado(rol, hereda ? new[] { patente } : Array.Empty<string>(), false, (patente, Enum.Parse<EfectoPatente>(excepcion))).Detalle;
        var vista = PermisosIndividualesService.Evaluar(detalle, new[] { new CambioPermiso(patente, AccionPermiso.Heredar) });
        Assert.Equal(esperado.EndsWith("a No"), vista.ReduceAcceso);
        var html = await Renderizar(new ConfirmarPermisosViewModel { PersonaId = 1, Nombre = "Laura Gómez", Vista = vista,
            Cambios = new() { new() { Patente = patente } } }, "Confirmar");
        Assert.Contains(esperado, html);
    }

    private static async Task<string> Renderizar<T>(T modelo, string vista = "Index")
    {
        var assembly = typeof(PermisosIndividualesController).Assembly;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = assembly.GetName().Name });
        builder.Services.AddControllersWithViews().AddApplicationPart(assembly);
        await using var app = builder.Build(); // No iniciar Program, host ni SQL.
        using var scope = app.Services.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var route = new RouteData(); route.Values["controller"] = "PermisosIndividuales"; route.Values["action"] = vista;
        route.Routers.Add(new Router());
        var action = new ActionContext(http, route, new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        var view = scope.ServiceProvider.GetRequiredService<ICompositeViewEngine>().GetView(null, $"/Views/PermisosIndividuales/{vista}.cshtml", false);
        Assert.True(view.Success);
        var data = new ViewDataDictionary<T>(new EmptyModelMetadataProvider(), new ModelStateDictionary()) { Model = modelo };
        using var writer = new StringWriter();
        await view.View.RenderAsync(new ViewContext(action, view.View, data, new TempDataDictionary(http, new TempData()), writer, new HtmlHelperOptions()));
        return System.Net.WebUtility.HtmlDecode(writer.ToString());
    }

    private sealed class Router : IRouter
    {
        public Task RouteAsync(RouteContext context) => Task.CompletedTask;
        public VirtualPathData GetVirtualPath(VirtualPathContext context) => new(this, $"/{context.Values["controller"]}/{context.Values["action"]}");
    }

    private sealed class TempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
}
