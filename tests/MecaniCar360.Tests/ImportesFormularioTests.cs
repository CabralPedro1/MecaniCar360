using Microsoft.AspNetCore.Builder;
using System.Globalization;
using MecaniCar360.Controllers;
using MecaniCar360.Data;
using MecaniCar360.Helpers;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace MecaniCar360.Tests;

public class ImportesFormularioTests
{
    public sealed class Importes { public decimal Precio { get; set; } public decimal? Opcional { get; set; } }
    private sealed class BindingController : Controller { }

    [Theory]
    [InlineData("es-AR", "10.55", "10.55")]
    [InlineData("es-AR", "10,55", "10.55")]
    [InlineData("en-US", "10.55", "10.55")]
    [InlineData("en-US", "10,55", "10.55")]
    [InlineData("es-AR", "1055", "1055")]
    [InlineData("es-AR", "0", "0")]
    [InlineData("es-AR", "-10.55", "-10.55")]
    [InlineData("es-AR", "10.555", "10.555")]
    [InlineData("es-AR", "9999999999999999.99", "9999999999999999.99")]
    public async Task Formulario_PreservaValorSinRedondear(string cultura, string entrada, string esperado)
    {
        var (modelo, valido, _) = await Bind(cultura, entrada, "");
        Assert.True(valido);
        Assert.Equal(decimal.Parse(esperado, CultureInfo.InvariantCulture), modelo.Precio);
        Assert.Null(modelo.Opcional);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1.000,25")]
    [InlineData("1,000.25")]
    [InlineData("1 000")]
    [InlineData("1e2")]
    [InlineData("")]
    [InlineData("79228162514264337593543950336")]
    public async Task Formulario_RechazaImporteInvalido(string entrada)
    {
        var (_, valido, estado) = await Bind("es-AR", entrada, "");
        Assert.False(valido);
        Assert.NotEmpty(estado["Precio"]?.Errors ?? throw new InvalidOperationException());
    }

    [Fact]
    public async Task Opcional_InvalidoNoEquivaleAVacio()
    {
        var (_, valido, estado) = await Bind("es-AR", "10.55", "abc");
        Assert.False(valido);
        Assert.NotEmpty(estado["Opcional"]?.Errors ?? throw new InvalidOperationException());
    }

    [Fact]
    public async Task Query_ConservaBinderOriginal()
    {
        var (modelo, valido, _) = await Bind("es-AR", "10.55", "", true);
        Assert.True(valido);
        Assert.Equal(10.55m, modelo.Precio);
    }

    private static async Task<(Importes Modelo, bool Valido, ModelStateDictionary Estado)> Bind(
        string cultura, string entrada, string opcional, bool query = false)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddControllersWithViews(o => o.ModelBinderProviders.Insert(0, new DecimalFormularioBinderProvider()));
        await using var app = builder.Build(); // No arranque MVC de producción, SQL ni servidor.
        using var scope = app.Services.CreateScope();
        var controller = new BindingController { ControllerContext = new ControllerContext {
            HttpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider } } };
        var campos = new Dictionary<string, StringValues> { ["Precio"] = entrada, ["Opcional"] = opcional };
        IValueProvider provider = query
            ? new QueryStringValueProvider(BindingSource.Query, new QueryCollection(campos), CultureInfo.InvariantCulture)
            : new FormValueProvider(BindingSource.Form, new FormCollection(campos), CultureInfo.GetCultureInfo(cultura));
        var modelo = new Importes();
        var valido = await controller.TryUpdateModelAsync(modelo, "", provider, p => p.Precio, p => p.Opcional);
        return (modelo, valido, controller.ModelState);
    }

    [Fact]
    public async Task Compra_ModelStateInvalidoNoInvocaPersistencia()
    {
        var services = new ServiceCollection().AddLogging().AddHttpContextAccessor();
        services.AddDbContext<MecaniCarContext>(o => o.UseSqlServer("Server=not-used.invalid;Database=NeverOpened;Integrated Security=True")
            .AddInterceptors(new SinConexion()));
        services.AddScoped<PermisoService>(); services.AddScoped<AuditoriaService>();
        services.AddScoped<OrdenCompraService>(); services.AddScoped<ConfiguracionNegocioService>();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var http = new DefaultHttpContext();
        var controller = new OrdenCompraController(scope.ServiceProvider.GetRequiredService<OrdenCompraService>(),
            scope.ServiceProvider.GetRequiredService<ConfiguracionNegocioService>()) {
            ControllerContext = new ControllerContext { HttpContext = http },
            TempData = new TempDataDictionary(http, new TempDataVacia()) };
        controller.ModelState.AddModelError("precioVenta", "Importe inválido");
        var result = Assert.IsType<RedirectToActionResult>(await controller.AgregarItem(12, 1, 1, 10.55m, null));
        Assert.Equal("Detalle", result.ActionName);
        Assert.True(controller.TempData.ContainsKey("Error"));
        Assert.Empty(scope.ServiceProvider.GetRequiredService<MecaniCarContext>().ChangeTracker.Entries());
    }

    [Fact]
    public void Decimales_SinAvisosYModeloIdenticoAlSnapshot()
    {
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>()
            .UseSqlServer("Server=not-used.invalid;Database=NeverOpened;Integrated Security=True")
            .AddInterceptors(new SinConexion()).ConfigureWarnings(w => w.Throw(SqlServerEventId.DecimalTypeDefaultWarning)).Options);
        var properties = db.Model.GetEntityTypes().SelectMany(e => e.GetProperties())
            .Where(p => p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?)).ToList();
        Assert.Equal(20, properties.Count);
        Assert.All(properties, p => Assert.Equal("decimal(18,2)", p.GetColumnType()));
        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot?.Model ?? throw new InvalidOperationException();
        snapshot = db.GetService<IModelRuntimeInitializer>().Initialize(snapshot);
        var actual = db.GetService<IDesignTimeModel>().Model;
        Assert.Empty(db.GetService<IMigrationsModelDiffer>().GetDifferences(snapshot.GetRelationalModel(), actual.GetRelationalModel()));
    }

    private sealed class TempDataVacia : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
    private sealed class SinConexion : DbConnectionInterceptor
    {
        public override InterceptionResult ConnectionOpening(System.Data.Common.DbConnection c, ConnectionEventData d, InterceptionResult r) => throw new InvalidOperationException("SQL prohibido");
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(System.Data.Common.DbConnection c, ConnectionEventData d, InterceptionResult r, CancellationToken token = default) => throw new InvalidOperationException("SQL prohibido");
    }
}