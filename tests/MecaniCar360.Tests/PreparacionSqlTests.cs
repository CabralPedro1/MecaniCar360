using MecaniCar360.Data;
using MecaniCar360.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace MecaniCar360.Tests;

public sealed class PrepararSqlFactAttribute : FactAttribute
{
    public PrepararSqlFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MC360_PREPARAR_CONEXIONES")))
            Skip = "Requiere MC360_PREPARAR_CONEXIONES con bases MecaniCar360_Concurrency_<GUID> separadas por '|'.";
    }
}

/// Crea las bases descartables en la versión anterior del esquema, con su línea base de integridad, y las actualiza
/// con el arranque normal de la aplicación: es el mismo camino que recorre una base existente al instalar esta versión.
public class PreparacionSqlTests
{
    private const string VersionAnterior = "20261226010000_AceptacionYAnticipacion";

    [PrepararSqlFact]
    public async Task ArranqueNormal_ActualizaUnaBaseExistenteYConservaLaIntegridad()
    {
        foreach (var cadena in Environment.GetEnvironmentVariable("MC360_PREPARAR_CONEXIONES")!.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var cs = new SqlConnectionStringBuilder(cadena);
            Assert.True(ServidorSqlDePrueba.Permitido(cs.DataSource) && cs.IntegratedSecurity &&
                System.Text.RegularExpressions.Regex.IsMatch(cs.InitialCatalog, "^MecaniCar360_Concurrency_[0-9a-f]{32}$"),
                "Sólo se preparan bases descartables MecaniCar360_Concurrency_<GUID>.");
            await using (var master = new SqlConnection(new SqlConnectionStringBuilder(cs.ConnectionString) { InitialCatalog = "master" }.ConnectionString))
            {
                await master.OpenAsync();
                await using var crear = master.CreateCommand();
                crear.CommandText = $"CREATE DATABASE [{cs.InitialCatalog}]"; // Falla si ya existe: nunca reutiliza una base.
                await crear.ExecuteNonQueryAsync();
            }
            var opciones = new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(cs.ConnectionString).Options;
            await using (var previa = new MecaniCarContext(opciones))
            {
                await previa.GetService<IMigrator>().MigrateAsync(VersionAnterior);
                var respaldo = Path.Combine(Path.GetTempPath(), cs.InitialCatalog + ".bak");
                await previa.Database.ExecuteSqlAsync($"DECLARE @base sysname = DB_NAME(); BACKUP DATABASE @base TO DISK = {respaldo} WITH CHECKSUM, INIT");
                await new IntegridadService(previa).InicializarAsync(respaldo, true, true);
            }
            await using var app = MecaniCar360.Program.CrearAplicacion(
                ["--environment", "Development", "--applicationName", "MecaniCar360", "--contentRoot", Raiz()],
                builder =>
                {
                    builder.Configuration.Sources.Clear();
                    builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:DefaultConnection"] = cs.ConnectionString,
                        ["BootstrapAdmin:Email"] = "preparacion@example.invalid",
                        ["Invitaciones:UrlBase"] = "http://localhost:5190/",
                        ["Integridad:DirectorioIncidentes"] = Path.Combine(Path.GetTempPath(), cs.InitialCatalog)
                    });
                    builder.Logging.ClearProviders();
                });
            var integridad = app.Services.GetRequiredService<EstadoIntegridad>().Resultado;
            Assert.True(integridad.EsValida, string.Join(" | ", integridad.Errores));
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MecaniCarContext>();
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            Assert.False(db.Database.HasPendingModelChanges());
            Assert.True(await db.Patentes.AnyAsync(p => p.Nombre == FacturaService.PatenteAnular && p.Activo));
        }
    }

    private static string Raiz()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "MecaniCar360.csproj"))) d = d.Parent;
        return d!.FullName;
    }
}
