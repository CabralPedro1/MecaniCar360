using MecaniCar360.Data;
using MecaniCar360.Helpers;
using Microsoft.EntityFrameworkCore;
namespace MecaniCar360.Services;

public sealed class AutorregistroMantenimientoWorker(IServiceScopeFactory scopes, EstadoIntegridad integridad,
    AutorregistroOpciones opciones, ILogger<AutorregistroMantenimientoWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(opciones.IntervaloWorker);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (!integridad.Resultado.EsValida) continue;
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<MecaniCarContext>();
                if ((await db.Database.GetPendingMigrationsAsync(stoppingToken)).Any())
                { logger.LogWarning("Mantenimiento de autorregistros suspendido: existen migraciones pendientes."); continue; }
                var r = await scope.ServiceProvider.GetRequiredService<AutorregistroMantenimientoService>().EjecutarAsync(stoppingToken);
                if (r.Recordatorios + r.Eliminados + r.Conservados > 0)
                    logger.LogInformation("Autorregistros: {Recordatorios} recordatorios, {Eliminados} eliminados, {Conservados} conservados.",
                        r.Recordatorios, r.Eliminados, r.Conservados);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Models.DTOs.IntegridadException ex) { integridad.Comprometer(ex.Errores); }
            catch { logger.LogWarning("No se completó el mantenimiento de autorregistros. No se omiten controles."); }
        }
    }
}
