using MecaniCar360.Data;
using Microsoft.EntityFrameworkCore;
namespace MecaniCar360.Services;

public sealed class AusenciasTurnosWorker(IServiceScopeFactory scopes, EstadoIntegridad integridad,
    ILogger<AusenciasTurnosWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (!integridad.Resultado.EsValida) continue;
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<MecaniCarContext>();
                if ((await db.Database.GetPendingMigrationsAsync(stoppingToken)).Any())
                { logger.LogWarning("Ausencias suspendidas: existen migraciones pendientes."); continue; }
                await scope.ServiceProvider.GetRequiredService<RecepcionAgendaService>().ActualizarAusenciasAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Models.DTOs.IntegridadException ex) { integridad.Comprometer(ex.Errores); }
            catch { logger.LogWarning("No se completó la revisión de ausencias. Revise esquema, zona horaria y disponibilidad SQL. No se omiten controles."); }
        }
    }
}
