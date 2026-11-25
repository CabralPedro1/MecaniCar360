using System.Text;
using System.Text.Json;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace MecaniCar360.Concurrency;

// Privileged setup only. Never linked into the restricted runner.
internal static class CatalogosMigrationProbe
{
    public const string Previous = "20261116192945_ConfigurarCuposRecepcion";
    public const string Target = "20261120023415_ExcepcionesVehiculoCompatibilidadRepuestos";
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    private static void Evidence(IsolatedDatabaseGuard guard, string name, object value)
    {
        var directory = Path.Combine(Path.GetTempPath(), guard.Database, "migration-evidence");
        Directory.CreateDirectory(directory);
        using var file = new FileStream(Path.Combine(directory, name + ".json"), FileMode.CreateNew, FileAccess.Write);
        JsonSerializer.Serialize(file, value);
    }
    public static async Task PreparePreviousAsync(MecaniCarContext db, IsolatedDatabaseGuard guard)
    {
        Require(db.Database.GetMigrations().Last() == Target, "Unexpected latest migration; stop and review scope.");
        await db.GetService<IMigrator>().MigrateAsync(Previous);
        // Fixture arrangement before the FIRST integrity initialization: the current
        // EF vehicle model cannot save against the old schema. The part is hashed
        // by that initial baseline, never inserted over an existing baseline.
        // No production accounts or data are read.
        using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.CommandText = """
            DECLARE @brand int, @model int;
            INSERT dbo.Marcas(Nombre,Activo,FechaCreacion) VALUES(@label,1,SYSDATETIME());
            SET @brand=CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.Modelos(Nombre,MarcaId,Activo,FechaCreacion) VALUES(@label,@brand,1,SYSDATETIME());
            SET @model=CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.Vehiculos(Patente,MarcaId,ModeloId,Anio,Color,Kilometraje,FechaCreacion,Activo)
            VALUES(N'ZZ999ZZ',@brand,@model,2024,N'Fixture',123,SYSDATETIME(),1);
            DECLARE @vehicle int=CONVERT(int,SCOPE_IDENTITY());
            INSERT dbo.Repuestos(SKU,Nombre,PrecioVenta,StockActual,StockMinimo,Activo,FechaCreacion)
            VALUES(N'LEGACY-MIGRATION',@label,10,0,0,1,SYSUTCDATETIME());
            SELECT @vehicle;
            """;
        var p=cmd.CreateParameter(); p.ParameterName="@label"; p.Value="TEST_MIGRATION_"+guard.RunId; cmd.Parameters.Add(p);
        var id=Convert.ToInt32(await cmd.ExecuteScalarAsync());
        Evidence(guard,"previous",new { guard.RunId,guard.Database,Migration=Previous,VehicleId=id });
    }
    // Capture original columns explicitly: added nullable columns must not change
    // the digest. Includes protected data and DVV, excludes only migration history.
    private static async Task<Dictionary<string,string>> Columns(MecaniCarContext db)
    {
        using var cmd=db.Database.GetDbConnection().CreateCommand();
        cmd.CommandText="""
            SELECT QUOTENAME(SCHEMA_NAME(t.schema_id))+'.'+QUOTENAME(t.name),
              STRING_AGG(CONVERT(nvarchar(max),QUOTENAME(c.name)),',') WITHIN GROUP(ORDER BY c.column_id)
            FROM sys.tables t JOIN sys.columns c ON t.object_id=c.object_id
            WHERE t.name <> '__EFMigrationsHistory' GROUP BY t.schema_id,t.name ORDER BY t.schema_id,t.name
            """;
        var result=new Dictionary<string,string>();
        using var rows=await cmd.ExecuteReaderAsync();
        while(await rows.ReadAsync()) result.Add(rows.GetString(0),rows.GetString(1));
        return result;
    }
    private static async Task<byte[]> Digest(MecaniCarContext db, Dictionary<string,string> columns)
    {
        var text=new StringBuilder();
        foreach(var (table,projection) in columns.OrderBy(x=>x.Key,StringComparer.Ordinal))
        {
            using var cmd=db.Database.GetDbConnection().CreateCommand();
            cmd.CommandText=$"SELECT CASE WHEN EXISTS(SELECT 1 FROM {table}) THEN (SELECT {projection} FROM {table} FOR JSON PATH, INCLUDE_NULL_VALUES) ELSE N'[]' END";
            SnapshotJson.Append(text,table,await cmd.ExecuteScalarAsync());
        }
        return SnapshotJson.Hash(text);
    }
    private static async Task CheckIntegrity(MecaniCarContext db) =>
        Require((await new IntegridadService(db).VerificarAsync()).EsValida,"Integrity verification failed.");
    private static async Task CheckHistory(MecaniCarContext db, string last)
    {
        var all=db.Database.GetMigrations().ToArray();
        var expected=all.Take(Array.IndexOf(all,last)+1).ToArray();
        Require(expected.SequenceEqual(await db.Database.GetAppliedMigrationsAsync()),"Migration IDs differ.");
    }
    public static async Task UpgradeAsync(DbContextOptions<MecaniCarContext> options, IsolatedDatabaseGuard guard)
    {
        await using var db=new MecaniCarContext(options);
        await db.Database.OpenConnectionAsync(); await guard.CheckEffectiveAsync((SqlConnection)db.Database.GetDbConnection());
        await CheckHistory(db,Previous); await CheckIntegrity(db);
        var columns=await Columns(db); var before=await Digest(db,columns);
        await db.GetService<IMigrator>().MigrateAsync(Target);
        Require(before.SequenceEqual(await Digest(db,columns)),"Original rows or integrity baseline changed during migration.");
        await CheckHistory(db,Target); await CheckIntegrity(db); await CheckSchema(db);
        Require(!db.Database.HasPendingModelChanges(),"Model differs from snapshot.");
        Evidence(guard,"upgrade",new { guard.RunId,guard.Database,From=Previous,To=Target,OriginalTables=columns.Count,OriginalRowsAndDvhDvvUnchanged=true,Result="PASS" });
    }
    public static async Task RollbackAsync(DbContextOptions<MecaniCarContext> options, IsolatedDatabaseGuard guard)
    {
        await using var db=new MecaniCarContext(options);
        await db.Database.OpenConnectionAsync(); await guard.CheckEffectiveAsync((SqlConnection)db.Database.GetDbConnection());
        var columns=await Columns(db);
        columns.Remove("[dbo].[RepuestoModeloCompatible]");
        columns["[dbo].[Vehiculos]"]=columns["[dbo].[Vehiculos]"].Replace(",[MarcaManual]","").Replace(",[ModeloManual]","");
        var before=await Digest(db,columns);
        await db.GetService<IMigrator>().MigrateAsync(Previous);
        await CheckHistory(db,Previous); await CheckIntegrity(db);
        Require(before.SequenceEqual(await Digest(db,columns)),"Clean rollback changed original rows.");
        await db.GetService<IMigrator>().MigrateAsync(Target);
        await CheckHistory(db,Target); await CheckIntegrity(db); await CheckSchema(db);
        Require(before.SequenceEqual(await Digest(db,columns)),"Reapply changed original rows.");
        Evidence(guard,"rollback-clean",new { guard.Database,Result="PASS" });

        // Independent cases in this dedicated rollback database. Only the explicit
        // compatibility fixture is removed between cases; no database is cleaned.
        var part=new Repuesto { SKU="RB"+guard.RunId[..28],Nombre="Rollback fixture",PrecioVenta=10 };
        db.Repuestos.Add(part); await db.SaveChangesAsync();
        var relation=new RepuestoModeloCompatible { RepuestoId=part.Id,ModeloId=await db.Modelos.Where(x=>x.Nombre=="TEST_MIGRATION_"+guard.RunId).Select(x=>x.Id).SingleAsync() };
        db.RepuestoModelosCompatibles.Add(relation); await db.SaveChangesAsync();
        await RejectRollback(options,guard,"rollback-compatibility");
        db.RepuestoModelosCompatibles.Remove(relation); await db.SaveChangesAsync();
        Evidence(guard,"fixture-removal",new { RemovedOnlyCompatibilityFixture=true,part.Id,relation.ModeloId });
        db.Vehiculos.Add(new Vehiculo { Patente="ZZ998ZZ",Anio=2024,MarcaManual="Fixture",ModeloManual="Rollback" });
        await db.SaveChangesAsync();
        await RejectRollback(options,guard,"rollback-manual");
    }
    private static async Task CheckSchema(MecaniCarContext db)
    {
        using var cmd=db.Database.GetDbConnection().CreateCommand();
        cmd.CommandText="""
            SELECT
              (SELECT COUNT(*) FROM sys.foreign_keys WHERE parent_object_id=OBJECT_ID(N'dbo.RepuestoModeloCompatible')
                AND is_disabled=0 AND is_not_trusted=0 AND delete_referential_action=0),
              (SELECT COUNT(*) FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.RepuestoModeloCompatible')
                AND is_primary_key=1 AND is_unique=1 AND is_disabled=0),
              (SELECT COUNT(*) FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.RepuestoModeloCompatible')
                AND name=N'IX_RepuestoModeloCompatible_ModeloId' AND is_disabled=0),
              (SELECT COUNT(*) FROM sys.check_constraints WHERE name=N'CK_Vehiculos_ReferenciaCatalogoManual'
                AND is_disabled=0 AND is_not_trusted=0),
              (SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.Vehiculos')
                AND name IN (N'MarcaManual',N'ModeloManual') AND is_nullable=1 AND max_length=200),
              (SELECT COUNT(*) FROM sys.foreign_keys WHERE parent_object_id=OBJECT_ID(N'dbo.Vehiculos')
                AND referenced_object_id IN (OBJECT_ID(N'dbo.Marcas'),OBJECT_ID(N'dbo.Modelos')) AND is_disabled=0 AND is_not_trusted=0)
            """;
        using var row=await cmd.ExecuteReaderAsync(); Require(await row.ReadAsync(),"Missing schema evidence.");
        var expected=new[]{2,1,1,1,2,2};
        for(var i=0;i<expected.Length;i++) Require(row.GetInt32(i)==expected[i],"Unexpected SQL constraint/index/column metadata.");
    }
    private static async Task RejectRollback(DbContextOptions<MecaniCarContext> options, IsolatedDatabaseGuard guard, string name)
    {
        await using var read=new MecaniCarContext(options); await read.Database.OpenConnectionAsync();
        await guard.CheckEffectiveAsync((SqlConnection)read.Database.GetDbConnection());
        var columns=await Columns(read); var before=await Digest(read,columns);
        bool rejected=false;
        await using(var operation=new MecaniCarContext(options))
        {
            try { await operation.GetService<IMigrator>().MigrateAsync(Previous); }
            catch(SqlException ex) when(ex.Number==51000 && ex.Message.StartsWith("Reversion bloqueada:",StringComparison.Ordinal)) { rejected=true; }
        }
        Require(rejected,"Expected explicit rollback rejection was not observed.");
        await CheckHistory(read,Target); await CheckIntegrity(read); await CheckSchema(read);
        Require(before.SequenceEqual(await Digest(read,columns)),"Rejected rollback changed persisted rows.");
        Require(!read.Database.HasPendingModelChanges(),"Unexpected model difference.");
        // The complete new schema must still exist, not only its history entry.
        using var cmd=read.Database.GetDbConnection().CreateCommand();
        cmd.CommandText="SELECT COUNT(*) FROM sys.check_constraints WHERE name='CK_Vehiculos_ReferenciaCatalogoManual' AND is_disabled=0 AND is_not_trusted=0";
        Require(Convert.ToInt32(await cmd.ExecuteScalarAsync())==1,"Rollback damaged the CHECK constraint.");
        Evidence(guard,name,new { guard.Database,ExpectedSqlError=51000,RowsUnchanged=true,Integrity=true,Result="PASS" });
    }
}
