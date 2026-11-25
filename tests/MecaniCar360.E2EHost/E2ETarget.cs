using Microsoft.Data.SqlClient;
namespace MecaniCar360.E2E;

public sealed record E2ETarget(string RunId, string Connection, Uri Url)
{
    public const string Server = @"BOOK-JKTL5UI49E\CABRALPEDRO";
    public string Database => "MecaniCar360_E2E_" + RunId;
    public static E2ETarget Parse(string run, string connection, string url)
    {
        if (!Guid.TryParseExact(run, "N", out var id) || id == Guid.Empty || id.ToString("N") != run)
            throw new InvalidOperationException("Invalid E2E run ID.");
        var cs = new SqlConnectionStringBuilder(connection);
        if (cs.DataSource != Server || cs.InitialCatalog != "MecaniCar360_E2E_" + run ||
            !cs.IntegratedSecurity || cs.UserID.Length != 0 || cs.Password.Length != 0 ||
            cs.AttachDBFilename.Length != 0 || cs.FailoverPartner.Length != 0 || cs.UserInstance ||
            cs.Enlist || cs.MultipleActiveResultSets || !cs.Encrypt.Equals(SqlConnectionEncryptOption.Mandatory))
            throw new InvalidOperationException("Rejected E2E SQL target.");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.Host != "localhost" || uri.Port < 1024 || uri.Port is 7175 or 5190 ||
            uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.UserInfo.Length != 0)
            throw new InvalidOperationException("Rejected E2E origin.");
        cs.Pooling = false; cs.ConnectTimeout = 5;
        return new(run, cs.ConnectionString, uri);
    }
    public void ValidateMarker(string server, string database, string? run, string? purpose)
    {
        if (server != Server || database != Database || run != RunId || purpose != "E2E")
            throw new InvalidOperationException("Missing E2E isolation marker.");
    }
    // SELECT only. Neither host nor account preparation may create an unmarked database.
    public async Task CheckAsync(bool restricted, Action<E2EPreflightStage>? stage = null)
    {
        stage?.Invoke(E2EPreflightStage.Connection);
        await using var sql = new SqlConnection(Connection); await sql.OpenAsync();
        using var cmd = sql.CreateCommand();
        cmd.CommandText = """
            SELECT CONVERT(nvarchar(128),SERVERPROPERTY('ServerName')), DB_NAME(),
            (SELECT CONVERT(nvarchar(128),value) FROM sys.extended_properties WHERE class=0 AND name=N'MC360_E2E_Run'),
            (SELECT CONVERT(nvarchar(128),value) FROM sys.extended_properties WHERE class=0 AND name=N'MC360_E2E_Purpose'),
            IS_SRVROLEMEMBER('sysadmin'), HAS_DBACCESS(N'MecaniCar360'),
            HAS_PERMS_BY_NAME(NULL,NULL,'CONTROL SERVER'), HAS_PERMS_BY_NAME(NULL,NULL,'ALTER ANY DATABASE'),
            HAS_PERMS_BY_NAME(NULL,NULL,'CREATE ANY DATABASE'), IS_MEMBER('db_owner'),
            HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','CONTROL'), HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','ALTER'),
            HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','CREATE TABLE'), HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','BACKUP DATABASE')
            """;
        stage?.Invoke(E2EPreflightStage.IsolationQuery);
        using var r = await cmd.ExecuteReaderAsync();
        if (!await r.ReadAsync()) throw new InvalidOperationException("Missing SQL metadata.");
        stage?.Invoke(E2EPreflightStage.IsolationMarker);
        ValidateMarker(r.GetString(0),r.GetString(1),r.IsDBNull(2)?null:r.GetString(2),r.IsDBNull(3)?null:r.GetString(3));
        stage?.Invoke(E2EPreflightStage.RestrictedPrivileges);
        if (restricted)
            for (var i = 4; i < r.FieldCount; i++)
                if (r.IsDBNull(i) || Convert.ToInt32(r.GetValue(i)) != 0)
                    throw new InvalidOperationException("E2E host identity is not restricted.");
        await r.CloseAsync();
        if (restricted)
        {
            stage?.Invoke(E2EPreflightStage.ServerPermissions);
            cmd.CommandText="SELECT permission_name FROM sys.fn_my_permissions(NULL,'SERVER')";
            using var permissions=await cmd.ExecuteReaderAsync();
            while(await permissions.ReadAsync())
                if(permissions.GetString(0) is not ("CONNECT SQL" or "VIEW ANY DATABASE"))
                    throw new InvalidOperationException("Unexpected effective server permission.");
        }
    }
}
