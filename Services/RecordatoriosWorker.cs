using MecaniCar360.Data;
using Microsoft.EntityFrameworkCore;
namespace MecaniCar360.Services;

public sealed class RecordatoriosWorker(IServiceScopeFactory scopes, EstadoIntegridad integridad,
    ILogger<RecordatoriosWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (!integridad.Resultado.EsValida) continue;
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<MecaniCarContext>();
                if ((await db.Database.GetPendingMigrationsAsync(stoppingToken)).Any())
                { logger.LogWarning("Recordatorios suspendidos: existen migraciones pendientes."); continue; }
                await scope.ServiceProvider.GetRequiredService<RecordatoriosService>().EnviarPendientesAsync(DateTime.Now, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Models.DTOs.IntegridadException ex) { integridad.Comprometer(ex.Errores); }
            catch (Exception ex) { logger.LogWarning(ex, "No se completó el envío de recordatorios. Se reintenta en la próxima revisión."); }
        }
    }
}
