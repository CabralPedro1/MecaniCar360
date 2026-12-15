using System.Text.RegularExpressions;
using MecaniCar360.Data;
using MecaniCar360.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MecaniCar360.Concurrency;

public sealed class AutorregistroSqlTheoryAttribute : TheoryAttribute
{
    public AutorregistroSqlTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable("MC360_AUTOREG_EXECUTE") != "1")
            Skip = "Requiere MC360_AUTOREG_EXECUTE=1 y una base descartable preparada (ver README, sección Autorregistro).";
    }
}

// Entorno de las pruebas SQL del autorregistro. Sólo acepta una base descartable creada por
// MecaniCar360.ConcurrencySetup ("MecaniCar360_Concurrency_<GUID N>", con su marca de preparación):
// nunca MecaniCar360 ni MecaniCar360_Documentacion. No reemplaza al harness ConcurrencyEnvironment (que exige una
// identidad restringida y se conserva intacto): aquí la identidad es la del preparador, sólo sobre esa base.
public sealed class AutorregistroSqlEnvironment
{
    private static readonly Regex Nombre = new("^MecaniCar360_Concurrency_[0-9a-f]{32}$", RegexOptions.CultureInvariant);
    internal CorreoCuentaSimulado Correo { get; } = new();
    internal AvisosCorreoPrueba Avisos { get; } = new();
    internal RelojPrueba Reloj { get; } = new();
    internal TimeProvider? RelojScope { get; set; }
    private readonly Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider proteccion = new();
    private readonly string conexion;
    private readonly string baseDatos;

    public AutorregistroSqlEnvironment()
    {
        var cs = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("MC360_AUTOREG_CONNECTION")
            ?? throw new InvalidOperationException("MC360_AUTOREG_CONNECTION es obligatoria."));
        if (!string.Equals(cs.DataSource, IsolatedDatabaseGuard.Server, StringComparison.OrdinalIgnoreCase) || !cs.IntegratedSecurity ||
            !string.IsNullOrEmpty(cs.UserID) || !string.IsNullOrEmpty(cs.Password) || !string.IsNullOrEmpty(cs.AttachDBFilename) ||
            !Nombre.IsMatch(cs.InitialCatalog))
            throw new InvalidOperationException("Sólo se admite una base descartable MecaniCar360_Concurrency_<GUID> de la instancia local.");
        cs.Pooling = false; cs.Enlist = false; cs.MultipleActiveResultSets = false;
        conexion = cs.ConnectionString; baseDatos = cs.InitialCatalog;
    }

    public async Task<ActorContext> OpenAsync(int actor = 0)
    {
        var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(conexion).Options);
        try
        {
            await db.Database.OpenConnectionAsync();
            using var cmd = db.Database.GetDbConnection().CreateCommand();
            cmd.CommandText = "SELECT DB_NAME(), CONVERT(nvarchar(128),(SELECT value FROM sys.extended_properties WHERE class=0 AND name=N'MC360_Concurrency_Run'))";
            using (var r = await cmd.ExecuteReaderAsync())
            {
                if (!await r.ReadAsync() || r.GetString(0) != baseDatos || r.IsDBNull(1) || baseDatos != "MecaniCar360_Concurrency_" + r.GetString(1))
                    throw new InvalidOperationException("La base no es una preparación del harness o no coincide con la cadena.");
            }
            if (db.Database.HasPendingModelChanges() || (await db.Database.GetPendingMigrationsAsync()).Any())
                throw new InvalidOperationException("El esquema preparado no coincide con el código actual.");
            return new ActorContext(db, actor, Correo, proteccion, Avisos, RelojScope ?? Reloj);
        }
        catch { await db.DisposeAsync(); throw; }
    }

    // DVH/DVV válidos y todas las claves foráneas sin huérfanos (anti-joins de sólo lectura).
    public async Task VerifyAsync()
    {
        await using var scope = await OpenAsync();
        Assert.True((await new IntegridadService(scope.Db).VerificarAsync()).EsValida, "DVH/DVV debe seguir válido.");
        using var meta = scope.Db.Database.GetDbConnection().CreateCommand();
        meta.CommandText = """
          SELECT QUOTENAME(OBJECT_SCHEMA_NAME(f.parent_object_id))+'.'+QUOTENAME(OBJECT_NAME(f.parent_object_id)),
                 QUOTENAME(OBJECT_SCHEMA_NAME(f.referenced_object_id))+'.'+QUOTENAME(OBJECT_NAME(f.referenced_object_id)),
                 STRING_AGG(CONVERT(nvarchar(max),'p.'+QUOTENAME(pc.name)+' IS NOT NULL'),' AND '),
                 STRING_AGG(CONVERT(nvarchar(max),'p.'+QUOTENAME(pc.name)+'=r.'+QUOTENAME(rc.name)),' AND ')
          FROM sys.foreign_key_columns f
          JOIN sys.columns pc ON pc.object_id=f.parent_object_id AND pc.column_id=f.parent_column_id
          JOIN sys.columns rc ON rc.object_id=f.referenced_object_id AND rc.column_id=f.referenced_column_id
          GROUP BY f.constraint_object_id,f.parent_object_id,f.referenced_object_id
          """;
        var consultas = new List<string>();
        using (var filas = await meta.ExecuteReaderAsync())
            while (await filas.ReadAsync())
                consultas.Add($"SELECT COUNT_BIG(*) FROM {filas.GetString(0)} p WHERE {filas.GetString(2)} AND NOT EXISTS(SELECT 1 FROM {filas.GetString(1)} r WHERE {filas.GetString(3)})");
        foreach (var q in consultas)
        {
            using var c = scope.Db.Database.GetDbConnection().CreateCommand();
            c.CommandText = q;
            Assert.Equal(0L, Convert.ToInt64(await c.ExecuteScalarAsync()));
        }
    }
}
