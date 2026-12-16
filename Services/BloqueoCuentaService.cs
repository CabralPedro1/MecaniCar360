using System.Data;
using MecaniCar360.Data;
using MecaniCar360.Models;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services;

/// <summary>
/// Bloqueo temporal de cuentas por intentos fallidos consecutivos (SEG-04). Usa un contexto propio (alcance
/// independiente) para que el contador se confirme aunque la petición HTTP falle, y serializa los intentos
/// concurrentes con un bloqueo de fila. Sólo cuenta intentos sobre cuentas existentes y activas; el bloqueo no
/// se extiende mientras está vigente (un tercero no puede mantenerlo indefinidamente) ni cierra sesiones abiertas.
/// </summary>
public class BloqueoCuentaService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly BloqueoCuentaOpciones _opciones;
    private readonly ILogger<BloqueoCuentaService> _logger;
    private readonly TimeProvider _reloj;

    public BloqueoCuentaService(IServiceScopeFactory scopes, BloqueoCuentaOpciones opciones,
        ILogger<BloqueoCuentaService> logger, TimeProvider? reloj = null)
    {
        _scopes = scopes; _opciones = opciones; _logger = logger; _reloj = reloj ?? TimeProvider.System;
    }

    public BloqueoCuentaOpciones Opciones => _opciones;

    public async Task<bool> EstaBloqueadoAsync(int usuarioId)
    {
        if (!_opciones.Habilitado) return false;
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MecaniCarContext>();
        var ahora = _reloj.GetUtcNow().UtcDateTime;
        return await db.IntentosAcceso.AsNoTracking()
            .AnyAsync(i => i.UsuarioId == usuarioId && i.BloqueadoHastaUtc != null && i.BloqueadoHastaUtc > ahora);
    }

    /// <summary>Registra un fallo. Devuelve true si el fallo dejó la cuenta bloqueada (o ya lo estaba).</summary>
    public async Task<bool> RegistrarFalloAsync(int usuarioId)
    {
        if (!_opciones.Habilitado) return false;
        for (var intento = 0; intento < 3; intento++)
        {
            try { return await RegistrarFalloCoreAsync(usuarioId); }
            catch (DbUpdateException) when (intento < 2) { /* carrera de alta de la fila: reintentar */ }
            catch (Exception ex) when (ex is DbUpdateException or Microsoft.Data.SqlClient.SqlException)
            {
                _logger.LogError("No se pudo registrar el intento fallido. Tipo de error: {Tipo}.", ex.GetType().Name);
                return false;
            }
        }
        return false;
    }

    private async Task<bool> RegistrarFalloCoreAsync(int usuarioId)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MecaniCarContext>();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable); // bloqueo global de integridad primero
        var ahora = _reloj.GetUtcNow().UtcDateTime;
        var fila = await db.IntentosAcceso.FromSqlInterpolated(
            $"SELECT * FROM [IntentosAcceso] WITH (UPDLOCK, HOLDLOCK) WHERE [UsuarioId] = {usuarioId}").SingleOrDefaultAsync();
        if (!await db.Usuarios.AsNoTracking().AnyAsync(u => u.Id == usuarioId && u.Activo)) return false;
        if (fila == null)
        {
            fila = new IntentoAcceso { UsuarioId = usuarioId };
            db.IntentosAcceso.Add(fila);
        }
        else
        {
            await db.Entry(fila).ReloadAsync();
            if (fila.BloqueadoHastaUtc > ahora) return true; // vigente: no se extiende ni se suma
            if (fila.BloqueadoHastaUtc != null)
            {
                AuditoriaService.RegistrarEventoCuenta(db, "CUENTA_DESBLOQUEADA", usuarioId, "Vencido el plazo de bloqueo temporal.");
                fila.Fallidos = 0; fila.BloqueadoHastaUtc = null;
            }
        }
        fila.Fallidos++; fila.UltimoFalloUtc = ahora;
        var bloquea = fila.Fallidos >= _opciones.MaxIntentos;
        if (bloquea)
        {
            fila.BloqueadoHastaUtc = ahora.AddMinutes(_opciones.MinutosBloqueo);
            AuditoriaService.RegistrarEventoCuenta(db, "CUENTA_BLOQUEADA", usuarioId,
                $"Bloqueo temporal de {_opciones.MinutosBloqueo} min tras {fila.Fallidos} intentos fallidos consecutivos.");
        }
        await db.SaveChangesAsync(); await tx.CommitAsync();
        return bloquea;
    }

    /// <summary>Elimina el contador tras una autenticación exitosa.</summary>
    public async Task RestablecerAsync(int usuarioId)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MecaniCarContext>();
            if (!await db.IntentosAcceso.AsNoTracking().AnyAsync(i => i.UsuarioId == usuarioId)) return;
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM [IntentosAcceso] WHERE [UsuarioId] = {usuarioId}");
        }
        catch (Exception ex) when (ex is DbUpdateException or Microsoft.Data.SqlClient.SqlException)
        {
            _logger.LogError("No se pudo restablecer el contador de intentos. Tipo de error: {Tipo}.", ex.GetType().Name);
        }
    }
}
