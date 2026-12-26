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
    public void SeExigeElegirServicio_SoloEnTurnosDeServicio(TipoTurno tipo, int? servicio, bool falta) =>
        Assert.Equal(falta, TurnoService.FaltaServicio(tipo, servicio));

    [Fact]
    public void Presupuesto_ParteDelServicioAlPrecioReservado_AunqueElCatalogoCambie()
    {
        var servicio = new Servicio { Id = 4, Nombre = "Cambio de aceite", Precio = 60000m };
        var turno = new Turno { Tipo = TipoTurno.Servicio, ServicioId = 4, Servicio = servicio, ServicioNombre = "Cambio de aceite", ServicioPrecio = 45000m };
        var presupuesto = PresupuestoService.BorradorInicial(new OrdenTrabajo { Id = 8 }, turno);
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
        var presupuesto = PresupuestoService.BorradorInicial(new OrdenTrabajo { Id = 8 }, new Turno());
        Assert.Empty(presupuesto.Items);
        Assert.Equal(0m, presupuesto.Total);
    }

    private static Turno Reservado(DateTime? aceptado) => new()
    {
        Tipo = TipoTurno.Servicio, ServicioId = 4, ServicioNombre = "Cambio de aceite", ServicioPrecio = 45000m,
        ServicioAceptadoEl = aceptado, CreadoPorUsuarioId = 21
    };

    [Theory]
    [InlineData(true, 21)]
    [InlineData(false, 7)]
    public void ServicioAceptado_GeneraPresupuestoAprobado_ConQuienLoDecidio(bool alReservar, int decide)
    {
        var aceptado = new DateTime(2026, 12, 20, 10, 0, 0);
        var presupuesto = PresupuestoService.AprobadoPorAceptacion(new OrdenTrabajo { Id = 8 }, Reservado(aceptado), 7, alReservar)!;
        Assert.Equal(EstadoPresupuesto.Aprobado, presupuesto.Estado);
        Assert.Equal(45000m, presupuesto.Total);
        var version = Assert.Single(presupuesto.Versiones);
        Assert.Equal((1, 45000m, EstadoPresupuestoVersion.Aprobado), (version.NumeroVersion, version.Total, version.Decision));
        Assert.Equal((aceptado, decide), (version.FechaDecision, version.DecididaPorUsuarioId));
        Assert.Equal(7, version.EnviadaPorUsuarioId);
        var item = Assert.Single(version.Items);
        Assert.Equal(("Cambio de aceite", 1, 45000m), (item.Descripcion, item.Cantidad, item.PrecioUnitario));
    }

    [Theory]
    [InlineData("Alineación", "Incluye filtro", "45000")] // mismo ID y precio, otro trabajo
    [InlineData("Cambio de aceite", "Sin filtro", "45000")]
    [InlineData("Cambio de aceite", null, "45000")]
    [InlineData("Cambio de aceite", "Incluye filtro", "45000.01")]
    public void ServicioModificadoDespuesDeMostrarse_ExigeConfirmarDeNuevo(string nombre, string? descripcion, string precio)
    {
        var servicio = new Servicio { Id = 4, Nombre = "Cambio de aceite", Descripcion = "Incluye filtro", Precio = 45000m };
        var vista = servicio.VersionVisible();
        Assert.Null(TurnoService.CambioDesdeQueSeMostro(servicio, vista));
        servicio.Precio = 45000.00m; // la escala del decimal no es un cambio
        Assert.Null(TurnoService.CambioDesdeQueSeMostro(servicio, vista));

        (servicio.Nombre, servicio.Descripcion) = (nombre, descripcion);
        servicio.Precio = decimal.Parse(precio, System.Globalization.CultureInfo.InvariantCulture);
        var aviso = TurnoService.CambioDesdeQueSeMostro(servicio, vista);
        Assert.Contains($"«{nombre}»", aviso);
        Assert.Contains("vuelva a confirmar", aviso);
        Assert.Null(TurnoService.CambioDesdeQueSeMostro(servicio, servicio.VersionVisible())); // segunda confirmación
        Assert.Null(TurnoService.CambioDesdeQueSeMostro(servicio, null)); // mostrador: se acepta en la recepción
    }

    [Fact]
    public void Ingreso_ExigeAceptacionSoloSiHayServicioSinAceptar()
    {
        Assert.True(IngresoVehiculoService.FaltaAceptarServicio(Reservado(null), false));
        Assert.False(IngresoVehiculoService.FaltaAceptarServicio(Reservado(null), true));
        Assert.False(IngresoVehiculoService.FaltaAceptarServicio(Reservado(DateTime.Now), false));
        Assert.False(IngresoVehiculoService.FaltaAceptarServicio(new Turno { Tipo = TipoTurno.Diagnostico }, false));
        Assert.False(IngresoVehiculoService.FaltaAceptarServicio(new Turno { Tipo = TipoTurno.Servicio }, false));
    }

    [Theory]
    [InlineData("2026-12-26T09:44:59", "habilita 15 minutos antes")]
    [InlineData("2026-12-25T10:00:00", "habilita 15 minutos antes")]
    [InlineData("2026-12-26T09:45:00", null)]
    [InlineData("2026-12-26T10:00:00", null)]
    [InlineData("2026-12-26T23:59:59", null)]
    [InlineData("2026-12-27T00:00:00", "ya no permite el ingreso")]
    public void Ingreso_SoloDesdeQuinceMinutosAntesYDuranteElDia(string ahora, string? motivo)
    {
        var resultado = IngresoVehiculoService.FueraDeHorario(new DateTime(2026, 12, 26, 10, 0, 0),
            DateTime.Parse(ahora, System.Globalization.CultureInfo.InvariantCulture), IngresoVehiculoService.MinutosAnticipoPredeterminado);
        if (motivo == null) Assert.Null(resultado); else Assert.Contains(motivo, resultado);
    }

    [Fact]
    public void SinAceptacionOSinServicio_NoSeApruebaNada()
    {
        Assert.Null(PresupuestoService.AprobadoPorAceptacion(new OrdenTrabajo { Id = 8 }, Reservado(null), 7, false));
        Assert.Null(PresupuestoService.AprobadoPorAceptacion(new OrdenTrabajo { Id = 8 }, new Turno { ServicioAceptadoEl = DateTime.Now }, 7, true));
    }

    [Theory]
    [InlineData("Cambio de aceite", 45000, null, true)]
    [InlineData("Cambio de aceite", 40000, null, false)]
    [InlineData("Pastillas de freno", 45000, null, false)]
    [InlineData("Cambio de aceite", 45000, 3, false)]
    public void ItemDelServicio_SeProtegeSoloSiFueAceptado(string descripcion, int precio, int? repuesto, bool esperado)
    {
        var item = new PresupuestoItem { Descripcion = descripcion, Cantidad = 1, PrecioUnitario = precio, RepuestoId = repuesto };
        Assert.Equal(esperado, PresupuestoService.EsServicioAceptado(Reservado(DateTime.Now), item));
        Assert.False(PresupuestoService.EsServicioAceptado(Reservado(null), item));
    }

    [Fact]
    public void FechaMaxima_IncluyeElUltimoDiaDelPlazo() =>
        Assert.Equal(new DateTime(2027, 1, 24), RecepcionAgendaService.FechaMaxima(new DateTime(2026, 12, 25, 21, 0, 0), 30));

    [Fact]
    public async Task Formulario_RecibeLaVersionQueVioElCliente()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddControllersWithViews(o => o.ModelBinderProviders.Insert(0, new MecaniCar360.Helpers.DecimalFormularioBinderProvider()));
        await using var app = builder.Build();
        using var scope = app.Services.CreateScope();
        var controller = new BindingController { ControllerContext = new ControllerContext {
            HttpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider } } };
        var campos = new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>
        { ["ServicioId"] = "9", ["VersionesVistas[4]"] = "A1", ["VersionesVistas[9]"] = "B2" };
        var modelo = new NuevoTurnoPropioViewModel();
        // Se ignora la validez global: el formulario de prueba omite vehículo, fecha y motivo.
        await controller.TryUpdateModelAsync(modelo, "", new FormValueProvider(BindingSource.Form, new FormCollection(campos),
            System.Globalization.CultureInfo.GetCultureInfo("es-AR")), m => m.ServicioId, m => m.VersionesVistas);
        Assert.DoesNotContain(controller.ModelState, e => e.Key.StartsWith("VersionesVistas") && e.Value!.Errors.Count > 0);
        Assert.Equal(9, modelo.ServicioId);
        Assert.Equal("B2", modelo.VersionesVistas[9]);
        Assert.Equal(2, modelo.VersionesVistas.Count);
    }

    private sealed class BindingController : Controller { }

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
        Assert.DoesNotContain("Sin especificar", html);
        if (!conServicios) return;
        Assert.Contains($"Cambio de aceite — $ {45000m:N2}", html);
        Assert.Contains($"name=\"VersionesVistas[4]\" value=\"{servicios[0].VersionVisible()}\"", html);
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
