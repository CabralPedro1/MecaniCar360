using MecaniCar360.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace MecaniCar360.Tests;

// Requiere MC360_SEG_CONNECTION (instancia con permiso de crear bases; base aislada MecaniCar360_Concurrency_<GUID>).
// Cada prueba crea y elimina sus propias bases MecaniCar360_Concurrency_<GUID>; no toca otras bases.
public class ControlHistorialMigracionesSqlTests
{
    private static SqlConnectionStringBuilder Base()
    {
        var cs = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("MC360_SEG_CONNECTION"));
        Assert.True(cs.DataSource == @"BOOK-JKTL5UI49E\CABRALPEDRO" && cs.InitialCatalog.StartsWith("MecaniCar360_Concurrency_") && cs.IntegratedSecurity);
        return cs;
    }

    private static async Task Exec(string cs, string sql) { await using var c = new SqlConnection(cs); await c.OpenAsync(); await using var cmd = c.CreateCommand(); cmd.CommandText = sql; await cmd.ExecuteNonQueryAsync(); }
    private static async Task<string> Foto(string cs)
    {
        await using var c = new SqlConnection(cs); await c.OpenAsync(); await using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT (SELECT STRING_AGG(CONVERT(nvarchar(max),name),',') WITHIN GROUP (ORDER BY name) FROM sys.tables)+'|'+ISNULL((SELECT STRING_AGG(MigrationId,',') WITHIN GROUP (ORDER BY MigrationId) FROM __EFMigrationsHistory),'')";
        try { return (string)(await cmd.ExecuteScalarAsync())!; } catch (SqlException) { return (string)(await Tablas(c))!; }
    }
    private static async Task<string?> Tablas(SqlConnection c) { await using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT ISNULL((SELECT STRING_AGG(CONVERT(nvarchar(max),name),',') WITHIN GROUP (ORDER BY name) FROM sys.tables),'')"; return (string?)await cmd.ExecuteScalarAsync(); }

    private static async Task ConBaseTemporal(Func<string, Task> prueba, string preparar)
    {
        var b = Base(); var nombre = "MecaniCar360_Concurrency_" + Guid.NewGuid().ToString("N");
        var master = new SqlConnectionStringBuilder(b.ConnectionString) { InitialCatalog = "master" }.ConnectionString;
        var cs = new SqlConnectionStringBuilder(b.ConnectionString) { InitialCatalog = nombre }.ConnectionString;
        await Exec(master, $"CREATE DATABASE [{nombre}]");
        try { if (preparar != "") await Exec(cs, preparar); await prueba(cs); }
        finally { SqlConnection.ClearAllPools(); await Exec(master, $"ALTER DATABASE [{nombre}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{nombre}]"); }
    }

    private static MecaniCarContext Ctx(string cs) => new(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(cs).Options);
    private static IConfiguration Cfg() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["BootstrapAdmin:Email"] = "bootstrap@example.invalid" }).Build();

    private const string Historial = "CREATE TABLE dbo.__EFMigrationsHistory (MigrationId nvarchar(150) NOT NULL PRIMARY KEY, ProductVersion nvarchar(32) NOT NULL);";

    [SegSqlFact]
    public async Task BaseVacia_EsNueva()
    {
        await ConBaseTemporal(async cs => { using var db = Ctx(cs); var r = ControlHistorialMigraciones.Evaluar(db); Assert.Equal(EstadoHistorialMigraciones.BaseNueva, r.Estado); Assert.True(r.PuedeMigrar); }, "");
    }

    [SegSqlFact]
    public async Task HistorialAnterior_SeRechazaAntesDeCualquierEscritura()
    {
        var sql = Historial + "CREATE TABLE dbo.Usuarios (Id int NOT NULL PRIMARY KEY); INSERT dbo.Usuarios VALUES (1);" +
                  $"INSERT dbo.__EFMigrationsHistory VALUES ('{ControlHistorialMigraciones.MarcadorHistorialAnterior}','8.0.2'),('20261216054617_CambioEmailClienteAutoservicio','8.0.2');";
        await ConBaseTemporal(async cs =>
        {
            var antes = await Foto(cs);
            using (var db = Ctx(cs)) Assert.Equal(EstadoHistorialMigraciones.HistorialAnterior, ControlHistorialMigraciones.Evaluar(db).Estado);
            using (var db = Ctx(cs))
            {
                var ex = Assert.Throws<BaseIncompatibleException>(() => InicializadorBD.Inicializar(db, Cfg()));
                Assert.Contains("anterior a la consolidación", ex.Message);
            }
            using (var db = Ctx(cs)) Assert.Throws<BaseIncompatibleException>(() => ControlHistorialMigraciones.ExigirCompatible(db));
            // Ningún esquema, seed ni historial cambió: mismas tablas y mismas migraciones registradas, mismo dato.
            Assert.Equal(antes, await Foto(cs));
            await using var c = new SqlConnection(cs); await c.OpenAsync(); await using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM dbo.Usuarios"; Assert.Equal(1, (int)(await cmd.ExecuteScalarAsync())!);
        }, sql);
    }

    [SegSqlFact]
    public async Task TablasSinHistorial_HistorialMezcladoOAjeno_SeRechazan()
    {
        await ConBaseTemporal(async cs => { using var db = Ctx(cs); Assert.Equal(EstadoHistorialMigraciones.Desconocido, ControlHistorialMigraciones.Evaluar(db).Estado); Assert.Throws<BaseIncompatibleException>(() => InicializadorBD.Inicializar(db, Cfg())); }, "CREATE TABLE dbo.Cualquiera (Id int);");
        await ConBaseTemporal(async cs => { using var db = Ctx(cs); Assert.Equal(EstadoHistorialMigraciones.Desconocido, ControlHistorialMigraciones.Evaluar(db).Estado); }, Historial + $"CREATE TABLE dbo.Usuarios (Id int); INSERT dbo.__EFMigrationsHistory VALUES ('{ControlHistorialMigraciones.MarcadorHistorialAnterior}','8.0.2'),('20261217012633_InitialCreate','8.0.2');");
        await ConBaseTemporal(async cs => { using var db = Ctx(cs); Assert.Equal(EstadoHistorialMigraciones.Desconocido, ControlHistorialMigraciones.Evaluar(db).Estado); }, Historial + "CREATE TABLE dbo.Usuarios (Id int); INSERT dbo.__EFMigrationsHistory VALUES ('20200101000000_Ajena','8.0.2');");
    }

    [SegSqlFact]
    public async Task InstalacionNueva_Consolidada_Y_ArranquesPosteriores()
    {
        await ConBaseTemporal(async cs =>
        {
            using (var db = Ctx(cs)) { db.Database.Migrate(); }
            using (var db = Ctx(cs)) { var r = ControlHistorialMigraciones.Evaluar(db); Assert.Equal(EstadoHistorialMigraciones.Consolidada, r.Estado); Assert.True(r.PuedeMigrar); ControlHistorialMigraciones.ExigirCompatible(db); }
            // Un segundo arranque no tiene migraciones pendientes ni intenta recrear el esquema.
            using (var db = Ctx(cs)) { Assert.Empty(db.Database.GetPendingMigrations()); Assert.Equal(db.Database.GetMigrations(), db.Database.GetAppliedMigrations()); }
        }, "");
    }

    [SegSqlFact]
    public async Task Down_RechazaConCuentasYSinDatosRevierteElEsquema()
    {
        await ConBaseTemporal(async cs =>
        {
            using (var db = Ctx(cs)) db.Database.Migrate();
            await Exec(cs, "INSERT dbo.Personas (Nombre, Apellido, Activo) VALUES (N'Prueba', N'Prueba', 1)");
            using (var db = Ctx(cs))
            {
                var antes = await Foto(cs);
                await Exec(cs, "SET NOCOUNT ON; DECLARE @p int=(SELECT TOP 1 Id FROM dbo.Personas); INSERT dbo.Usuarios (PersonaId, Username, EmailLogin, SecurityStamp, Activo, PrimerLogin, FechaCreacion) VALUES (@p, N'zz', N'zz@example.invalid', N'x', 0, 1, SYSUTCDATETIME())");
                var ex = await Assert.ThrowsAnyAsync<Exception>(() => Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>(db).MigrateAsync("0"));
                Assert.Contains("51002", ex.ToString());
                Assert.NotEqual("", await Foto(cs)); Assert.Contains("Usuarios", await Foto(cs));
            }
        }, "");
    }
}
