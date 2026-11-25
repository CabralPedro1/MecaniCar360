using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using MecaniCar360.Data;
using MecaniCar360.E2E;
using MecaniCar360.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
namespace MecaniCar360.Concurrency;
internal static class E2EPreparation
{
    public static bool Authorized(string[] args) => E2EPreparationConsent.IsAuthorized(args,
        Environment.GetEnvironmentVariable("MC360_E2E_PREPARE"),
        Environment.GetEnvironmentVariable("MC360_E2E_EXECUTE"),
        Environment.GetEnvironmentVariable("MC360_CONCURRENCY_EXECUTE"),
        Environment.GetEnvironmentVariable("MC360_INTEGRATION_12C1"));
    public static async Task<int> RunAsync(string[] args)
    {
        if(!Authorized(args)||!OperatingSystem.IsWindows()) { Console.Error.WriteLine("E2E_PREPARATION_NOT_AUTHORIZED");return 2; }
        return await WindowsAsync();
    }
    [SupportedOSPlatform("windows")]
    private static async Task<int> WindowsAsync()
    {
        string? folder=null; var stage="identity";
        try
        {
            using var identity=WindowsIdentity.GetCurrent();
            if(!identity.Name.Equals(@"BOOK-JKTL5UI49E\cabra",StringComparison.OrdinalIgnoreCase) ||
               !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                throw new InvalidOperationException("Elevated preparer identity required for private credential ACL.");
            // Exactly one GUID per invocation. No supplied/reused database name accepted.
            var run=Guid.NewGuid().ToString("N");
            var cs=new SqlConnectionStringBuilder { DataSource=E2ETarget.Server,InitialCatalog="MecaniCar360_E2E_"+run,
                IntegratedSecurity=true,Encrypt=true,TrustServerCertificate=true,Enlist=false,MultipleActiveResultSets=false };
            var target=E2ETarget.Parse(run,cs.ConnectionString,Environment.GetEnvironmentVariable("MC360_E2E_URL")??"https://localhost:7275");
            var runnerSid=(SecurityIdentifier)new NTAccount(E2EPreflight.Runner).Translate(typeof(SecurityIdentifier));
            folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"MecaniCar360-E2E",run);
            if(Directory.Exists(folder)) throw new InvalidOperationException("Existing evidence directory.");
            var directory=Directory.CreateDirectory(folder);
            var acl=new DirectorySecurity();acl.SetAccessRuleProtection(true,false);
            foreach(var sid in new[]{"S-1-5-18","S-1-5-32-544"})
                acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid),FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
            acl.AddAccessRule(new FileSystemAccessRule(runnerSid,FileSystemRights.ReadAndExecute,
                InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
            directory.SetAccessControl(acl);
            void Evidence(string name,object value) { using var f=new FileStream(Path.Combine(folder,name),FileMode.CreateNew);JsonSerializer.Serialize(f,value); }
            Evidence("planned.json",new{RunId=run,target.Database,Server=E2ETarget.Server,State="PLANNED"});
            stage="server-isolation";
            var master=new SqlConnectionStringBuilder(target.Connection){InitialCatalog="master"};
            await using(var sql=new SqlConnection(master.ConnectionString))
            {
                await sql.OpenAsync();using var cmd=sql.CreateCommand();
                cmd.CommandText=$$"""
                    SELECT CONVERT(nvarchar(128),SERVERPROPERTY('ServerName')), DB_NAME(), IS_SRVROLEMEMBER('sysadmin'),
                    (SELECT COUNT(*) FROM sys.databases WHERE name=@db),
                    (SELECT COUNT(*) FROM sys.server_principals WHERE name=@runner AND type='U' AND is_disabled=0)
                    """;
                cmd.Parameters.AddWithValue("@db",target.Database);cmd.Parameters.AddWithValue("@runner",E2EPreflight.Runner);
                using(var r=await cmd.ExecuteReaderAsync())
                    if(!await r.ReadAsync()||r.GetString(0)!=E2ETarget.Server||r.GetString(1)!="master"||r.GetInt32(2)!=1||r.GetInt32(3)!=0||r.GetInt32(4)!=1)
                        throw new InvalidOperationException("Unexpected server/preparer/existing target/login.");
                cmd.Parameters.Clear();
                // Read-only impersonation is only an early preparation check, never proof of a real runner login.
                cmd.CommandText=$$"""
                    EXECUTE AS LOGIN=N'{{E2EPreflight.Runner}}';
                    SELECT HAS_DBACCESS(N'MecaniCar360'),IS_SRVROLEMEMBER('sysadmin'),
                    (SELECT COUNT(*) FROM sys.fn_my_permissions(NULL,'SERVER') WHERE permission_name NOT IN ('CONNECT SQL','VIEW ANY DATABASE')),
                    (SELECT COUNT(*) FROM sys.databases WHERE name LIKE N'MecaniCar360[_]Concurrency[_]%' AND HAS_DBACCESS(name)=1);
                    REVERT;
                    """;
                using(var r=await cmd.ExecuteReaderAsync())
                {
                    if(!await r.ReadAsync())throw new InvalidOperationException("Missing isolation evidence.");
                    for(var i=0;i<4;i++)if(r.IsDBNull(i)||Convert.ToInt32(r.GetValue(i))!=0)throw new InvalidOperationException("Runner isolation failed; permissions are not repaired.");
                }
                cmd.CommandText="SELECT IS_SRVROLEMEMBER('sysadmin')";
                if(Convert.ToInt32(await cmd.ExecuteScalarAsync())!=1)throw new InvalidOperationException("Preparer context not restored.");
                stage="create-database";
                cmd.CommandText=$"CREATE DATABASE [{target.Database}]";await cmd.ExecuteNonQueryAsync();
            }
            stage="migrations";
            var options=new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(target.Connection).Options;
            await using(var db=new MecaniCarContext(options)) await db.Database.MigrateAsync();
            stage="backup"; string backup;
            await using(var sql=new SqlConnection(target.Connection))
            { await sql.OpenAsync(); backup=await PreparationBackup.CreateVerifiedAsync(sql,target.Database); }
            Evidence("backup.json",new{Path=backup,CopyOnly=true,Checksum=true,VerifyOnly=true,Stage="schema-before-integrity"});
            stage="integrity-initialization";
            await using(var db=new MecaniCarContext(options)) await new IntegridadService(db).InicializarAsync(backup,true,true);
            stage="roles-seed";
            var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["BootstrapAdmin:Email"]="bootstrap-"+run+"@example.invalid"}).Build();
            await using(var db=new MecaniCarContext(options))
            {
                var state=new EstadoIntegridad(Path.Combine(folder,"integrity"),Path.Combine(folder,"unused-webroot"));
                await ArranqueIntegridad.EjecutarAsync(new IntegridadService(db),state,()=>InicializadorBD.Inicializar(db,config));
                if(!state.Resultado.EsValida)throw new InvalidOperationException("Seed integrity failed.");
            }
            await using(var sql=new SqlConnection(target.Connection))
            {
                await sql.OpenAsync();using var cmd=sql.CreateCommand();
                cmd.CommandText=$$"""
                    EXEC sys.sp_addextendedproperty @name=N'MC360_E2E_Run',@value=@run;
                    EXEC sys.sp_addextendedproperty @name=N'MC360_E2E_Purpose',@value=N'E2E';
                    EXEC sys.sp_addextendedproperty @name=N'MC360_E2E_State',@value=N'PREPARING';
                    DECLARE @actor nvarchar(128)=ORIGINAL_LOGIN();
                    EXEC sys.sp_addextendedproperty @name=N'MC360_E2E_PreparedBy',@value=@actor;
                    """;
                cmd.Parameters.AddWithValue("@run",run);await cmd.ExecuteNonQueryAsync();
            }
            stage="accounts";
            var credentials=await E2EAccounts.PrepareAsync(target,true);
            // Already private before the first secret is written; no output of the returned accounts.
            Evidence("credentials.json",credentials);
            await using(var db=new MecaniCarContext(options))
            {
                if(db.Database.HasPendingModelChanges()||!db.Database.GetMigrations().SequenceEqual(await db.Database.GetAppliedMigrationsAsync())||
                    !(await new IntegridadService(db).VerificarAsync()).EsValida) throw new InvalidOperationException("Final schema/integrity failed.");
                Evidence("database-checks.json",new{Migrations=await db.Database.GetAppliedMigrationsAsync(),Integrity=true,Accounts=credentials.Length});
            }
            await using(var sql=new SqlConnection(target.Connection))
            {
                await sql.OpenAsync();using var cmd=sql.CreateCommand();
                stage="host-permissions";
                cmd.CommandText=$$"""
                    SET XACT_ABORT ON; BEGIN TRANSACTION;
                    CREATE USER [{{E2EPreflight.Runner}}] FOR LOGIN [{{E2EPreflight.Runner}}];
                    GRANT CONNECT,VIEW DEFINITION TO [{{E2EPreflight.Runner}}];
                    GRANT SELECT,INSERT,UPDATE,DELETE ON SCHEMA::dbo TO [{{E2EPreflight.Runner}}];
                    EXEC sys.sp_updateextendedproperty @name=N'MC360_E2E_State',@value=N'PREPARED';
                    COMMIT;
                    """;
                await cmd.ExecuteNonQueryAsync();
            }
            Evidence("prepared.json",new{RunId=run,target.Database,Server=E2ETarget.Server,Url=target.Url.ToString(),
                Credentials=Path.Combine(folder,"credentials.json"),State="PREPARED",Runner=E2EPreflight.Runner,
                Permissions=new[]{"CONNECT","VIEW DEFINITION","dbo SELECT","dbo INSERT","dbo UPDATE","dbo DELETE"}});
            Console.WriteLine($"E2E_PREPARED {target.Database}; manifest={Path.Combine(folder,"prepared.json")}");return 0;
        }
        catch(Exception ex)
        {
            if(folder!=null) try { File.WriteAllText(Path.Combine(folder,"failed.txt"),"FAILED stage="+stage+" type="+ex.GetType().Name+"; do not retry or delete."); } catch { }
            Console.Error.WriteLine("E2E_PREPARATION_FAILED stage="+stage+" type="+ex.GetType().Name+"; stop, preserve evidence; no retry.");return 1;
        }
    }
}
