using System.Net.NetworkInformation;
using System.Security.Principal;
using MecaniCar360.Data;
using MecaniCar360.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
namespace MecaniCar360.E2E;
public static class E2EPreflight
{
    public const string Runner = @"BOOK-JKTL5UI49E\MC360E2ERunner";
    public static void RequireRunner()
    {
        if (!OperatingSystem.IsWindows() || !WindowsIdentity.GetCurrent().Name.Equals(Runner,StringComparison.OrdinalIgnoreCase) ||
            WindowsIdentity.GetCurrent().Groups?.Contains(new SecurityIdentifier("S-1-5-32-544")) == true)
            throw new InvalidOperationException("Use the real Windows MC360E2ERunner session.");
    }
    public static void ValidateSession(string original, string effective, string? preparer, string? state)
    {
        if (!original.Equals(Runner,StringComparison.OrdinalIgnoreCase) ||
            !effective.Equals(Runner,StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(preparer) || preparer.Equals(original,StringComparison.OrdinalIgnoreCase) ||
            state != "PREPARED")
            throw new InvalidOperationException("Real runner/preparation state mismatch.");
    }
    public static void ValidateDatabasePermission(string permission)
    {
        // SQL Server 2022 metadata visibility; no administrative or DDL permissions.
        if(permission is not ("CONNECT" or "VIEW DEFINITION" or "SELECT" or "INSERT" or "UPDATE" or "DELETE" or
            "VIEW ANY COLUMN ENCRYPTION KEY DEFINITION" or "VIEW ANY COLUMN MASTER KEY DEFINITION" or
            "VIEW PERFORMANCE DEFINITION" or "VIEW SECURITY DEFINITION"))
            throw new InvalidOperationException("Unexpected effective database permission.");
    }
    public static async Task VerifyAsync(E2ETarget target, Action<E2EPreflightStage>? stage = null)
    {
        stage?.Invoke(E2EPreflightStage.WindowsIdentity);
        RequireRunner(); await target.CheckAsync(restricted:true, stage:stage);
        stage?.Invoke(E2EPreflightStage.Connection);
        await using var sql=new SqlConnection(target.Connection);await sql.OpenAsync();
        using var cmd=sql.CreateCommand();
        cmd.CommandText="""
            SELECT CONVERT(nvarchar(128),ORIGINAL_LOGIN()), CONVERT(nvarchar(128),SUSER_SNAME()),
            (SELECT CONVERT(nvarchar(128),value) FROM sys.extended_properties WHERE class=0 AND name=N'MC360_E2E_PreparedBy'),
            (SELECT CONVERT(nvarchar(128),value) FROM sys.extended_properties WHERE class=0 AND name=N'MC360_E2E_State'),
            HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','CONNECT'),HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','VIEW DEFINITION'),
            HAS_PERMS_BY_NAME('dbo','SCHEMA','SELECT'),HAS_PERMS_BY_NAME('dbo','SCHEMA','INSERT'),
            HAS_PERMS_BY_NAME('dbo','SCHEMA','UPDATE'),HAS_PERMS_BY_NAME('dbo','SCHEMA','DELETE'),
            (SELECT COUNT(*) FROM sys.databases WHERE name LIKE N'MecaniCar360[_]Concurrency[_]%' AND HAS_DBACCESS(name)=1)
            """;
        stage?.Invoke(E2EPreflightStage.SessionQuery);
        using(var r=await cmd.ExecuteReaderAsync())
        {
            if(!await r.ReadAsync()) throw new InvalidOperationException("Missing session evidence.");
            stage?.Invoke(E2EPreflightStage.SessionIdentity);
            ValidateSession(r.GetString(0), r.GetString(1), r.IsDBNull(2)?null:r.GetString(2), r.IsDBNull(3)?null:r.GetString(3));
            stage?.Invoke(E2EPreflightStage.RequiredPermissions);
            for(var i=4;i<=9;i++) if(r.IsDBNull(i)||Convert.ToInt32(r.GetValue(i))!=1) throw new InvalidOperationException("Missing required database permission.");
            stage?.Invoke(E2EPreflightStage.ConcurrencyIsolation);
            if(r.GetInt32(10)!=0) throw new InvalidOperationException("Runner still accesses a concurrency campaign.");
        }
        stage?.Invoke(E2EPreflightStage.DatabasePermissions);
        cmd.CommandText="SELECT permission_name FROM sys.fn_my_permissions(NULL,'DATABASE')";
        using(var r=await cmd.ExecuteReaderAsync())
            while(await r.ReadAsync())
                ValidateDatabasePermission(r.GetString(0));
        await using var db=new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(target.Connection).Options);
        stage?.Invoke(E2EPreflightStage.Model);
        if(db.Database.HasPendingModelChanges())
            throw new InvalidOperationException("Schema or integrity check failed.");
        stage?.Invoke(E2EPreflightStage.Migrations);
        if(!db.Database.GetMigrations().SequenceEqual(await db.Database.GetAppliedMigrationsAsync()))
            throw new InvalidOperationException("Schema or integrity check failed.");
        stage?.Invoke(E2EPreflightStage.Integrity);
        if(!(await new IntegridadService(db).VerificarAsync()).EsValida)
            throw new InvalidOperationException("Schema or integrity check failed.");
        stage?.Invoke(E2EPreflightStage.Port);
        if(IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x=>x.Port==target.Url.Port))
            throw new InvalidOperationException("Port already occupied.");
    }
}
