using System.Diagnostics;
using MecaniCar360.E2E;
using Xunit;
namespace MecaniCar360.Tests;
public class E2EPreflightDiagnosticTests
{
    [Fact]
    public void Sql2022MetadataPermissionsAreAcceptedButUnplannedPrivilegesAreRejected()
    {
        foreach(var permission in new[] { "CONNECT", "VIEW DEFINITION", "SELECT", "INSERT", "UPDATE", "DELETE",
            "VIEW ANY COLUMN ENCRYPTION KEY DEFINITION", "VIEW ANY COLUMN MASTER KEY DEFINITION",
            "VIEW PERFORMANCE DEFINITION", "VIEW SECURITY DEFINITION" })
            E2EPreflight.ValidateDatabasePermission(permission);
        foreach(var permission in new[] { "CONTROL", "CONTROL SERVER", "ALTER", "ALTER ANY USER",
            "CREATE TABLE", "CREATE PROCEDURE", "TAKE OWNERSHIP", "IMPERSONATE", "BACKUP DATABASE",
            "EXECUTE", "VIEW DATABASE STATE", "VIEW ANY SECURITY DEFINITION", "UNKNOWN", "" })
            Assert.Throws<InvalidOperationException>(() => E2EPreflight.ValidateDatabasePermission(permission));
    }
    [Fact]
    public void StagesHaveUniqueStableCodesAndOnlyFixedDescriptions()
    {
        var messages = Enum.GetValues<E2EPreflightStage>().Select(E2EPreflightDiagnostic.Describe).ToArray();
        Assert.Equal(17, messages.Distinct().Count());
        foreach (var stage in Enum.GetValues<E2EPreflightStage>())
        {
            var diagnostic = new E2EPreflightDiagnostic();
            diagnostic.Enter(stage);
            Assert.StartsWith($"E2E_PREFLIGHT_FAIL PF{(int)stage:000} stage={stage}; ", diagnostic.Failure());
            Assert.DoesNotContain("Server=", diagnostic.Failure());
            Assert.DoesNotContain(@"C:\", diagnostic.Failure());
        }
        Assert.StartsWith("E2E_PREFLIGHT_FAIL PF014", E2EPreflightDiagnostic.Describe(E2EPreflightStage.Model));
        Assert.StartsWith("E2E_PREFLIGHT_FAIL PF015", E2EPreflightDiagnostic.Describe(E2EPreflightStage.Migrations));
        Assert.StartsWith("E2E_PREFLIGHT_FAIL PF016", E2EPreflightDiagnostic.Describe(E2EPreflightStage.Integrity));
    }
    [Fact]
    public void UnknownStageFailsClosedWithoutFormattingArbitraryValues() =>
        Assert.Equal("E2E_PREFLIGHT_FAIL PF000; Etapa de diagnostico desconocida.",
            E2EPreflightDiagnostic.Describe((E2EPreflightStage)999));
    [Fact]
    public async Task UnauthorizedPreflightReportsSafeCodeAndNonzeroExitBeforeSql()
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardError=true, RedirectStandardOutput=true, UseShellExecute=false };
        start.ArgumentList.Add(typeof(E2EPreflight).Assembly.Location);
        start.ArgumentList.Add("--preflight");
        start.Environment["MC360_E2E_PREFLIGHT"]="0";
        start.Environment["MC360_E2E_EXECUTE"]="0";
        start.Environment["MC360_CONCURRENCY_EXECUTE"]="0";
        start.Environment["MC360_INTEGRATION_12C1"]="0";
        start.Environment["MC360_E2E_CONNECTION"]="sensitive-sentinel-never-output";
        using var process = Process.Start(start)!;
        var stderr = process.StandardError.ReadToEndAsync();
        var stdout = process.StandardOutput.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await process.WaitForExitAsync(timeout.Token);
        Assert.Equal(1,process.ExitCode);
        Assert.Equal("E2E_PREFLIGHT_FAIL PF001 stage=Authorization; Autorizacion explicita del proceso rechazada.", (await stderr).Trim());
        Assert.Equal("",await stdout);
    }
}
