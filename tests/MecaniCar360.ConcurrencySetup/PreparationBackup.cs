using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
namespace MecaniCar360.Concurrency;
internal static class PreparationBackup
{
    public static async Task<string> CreateVerifiedAsync(SqlConnection sql, string database)
    {
        if (!Regex.IsMatch(database,@"\AMecaniCar360_(?:Concurrency|E2E)_[a-f0-9]{32}\z"))
            throw new InvalidOperationException("Unsafe backup target.");
        using var check=sql.CreateCommand(); check.CommandText="SELECT DB_NAME()";
        if(Convert.ToString(await check.ExecuteScalarAsync())!=database) throw new InvalidOperationException("Backup database mismatch.");
        using var path=sql.CreateCommand();
        path.CommandText="SELECT CONVERT(nvarchar(4000),SERVERPROPERTY('InstanceDefaultBackupPath'))";
        var directory=Convert.ToString(await path.ExecuteScalarAsync());
        if(string.IsNullOrWhiteSpace(directory)) throw new InvalidOperationException("SQL backup directory unavailable.");
        var backup=Path.Combine(directory,database+"_"+Guid.NewGuid().ToString("N")+".bak");
        using var command=sql.CreateCommand();command.CommandTimeout=1800;
        command.CommandText=$"BACKUP DATABASE [{database}] TO DISK=@path WITH COPY_ONLY,CHECKSUM,STOP_ON_ERROR; RESTORE VERIFYONLY FROM DISK=@path WITH CHECKSUM,STOP_ON_ERROR;";
        command.Parameters.AddWithValue("@path",backup);await command.ExecuteNonQueryAsync();return backup;
    }
}
