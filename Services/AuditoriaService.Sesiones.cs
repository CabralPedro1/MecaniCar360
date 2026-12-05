using System.Security.Claims;
using MecaniCar360.Data;
using MecaniCar360.Models;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services;
public sealed partial class AuditoriaService
{
    // Persistir antes de emitir la cookie: un fallo nunca produce una sesión autenticada sin trazabilidad.
    public async Task<Guid?> IniciarSesionAuditadaAsync(ClaimsPrincipal principal)
    {
        try
        {
            var sesion = CrearSesion(principal, DateTime.UtcNow);
            await using var scope = _scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MecaniCarContext>();
            var stamp = principal.FindFirstValue(Usuario.SecurityStampClaim);
            if (!await db.Usuarios.AnyAsync(u => u.Id == sesion.UsuarioId && u.Activo && u.Persona.Activo && u.SecurityStamp == stamp))
                throw new UnauthorizedAccessException("Identidad no vigente.");
            db.SesionesAuditoria.Add(sesion);
            var evento = Crear("LOGIN_EXITOSO", "Sesion", null, sesion.UsuarioId, null);
            evento.SesionAuditoriaId = sesion.Id; evento.FechaUtc = sesion.InicioUtc;
            db.Auditorias.Add(evento);
            await db.SaveChangesAsync(); // Coordinador: sesión, evento y DVH/DVV atómicos.
            return sesion.Id;
        }
        catch (Exception ex)
        {
            _logger.LogError("Inicio de sesión auditada no disponible. Tipo: {Tipo}.", ex.GetType().Name);
            return null;
        }
    }

    internal static SesionAuditoria CrearSesion(ClaimsPrincipal principal, DateTime utc)
    {
        if (principal.Identity?.IsAuthenticated != true ||
            !int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var actor) || actor <= 0 || utc.Kind != DateTimeKind.Utc)
            throw new UnauthorizedAccessException("Identidad de sesión inválida.");
        var roles = string.Join(", ", principal.FindAll(ClaimTypes.Role).Select(c => c.Value).Distinct().Order(StringComparer.Ordinal));
        if (roles.Length > 1000) throw new InvalidOperationException("Perfiles fuera de rango.");
        return new SesionAuditoria { Id = Guid.NewGuid(), UsuarioId = actor, RolesInicio = roles, InicioUtc = utc };
    }

    internal static bool PrepararCierre(SesionAuditoria? sesion, DateTime utc)
    {
        if (sesion == null || sesion.CierreUtc.HasValue) return false;
        if (utc.Kind != DateTimeKind.Utc || utc < sesion.InicioUtc)
            throw new InvalidOperationException("Reloj anterior al inicio o sin UTC.");
        sesion.CierreUtc = utc; sesion.MotivoCierre = "Voluntario";
        return true;
    }

    private async Task CerrarSesionAuditadaAsync()
    {
        try
        {
            var actor = ObtenerActor();
            var id = SesionAuditoria.LeerId(_accessor.HttpContext?.User);
            if (!actor.HasValue || !id.HasValue) return; // No inventar cierre histórico.
            await using var scope = _scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MecaniCarContext>();
            await using var tx = await db.Database.BeginTransactionAsync(); // Bloqueo global antes de leer.
            var sesion = await db.SesionesAuditoria.SingleOrDefaultAsync(s => s.Id == id && s.UsuarioId == actor);
            var utc = DateTime.UtcNow;
            if (!PrepararCierre(sesion, utc)) return;
            var evento = Crear("LOGOUT", "Sesion", null, actor, null);
            evento.SesionAuditoriaId = id; evento.FechaUtc = utc;
            db.Auditorias.Add(evento);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (Exception ex)
        {
            // Logout de la cookie continúa en finally; jamás afirmar un cierre no persistido.
            _logger.LogError("No se pudo registrar cierre. Tipo: {Tipo}.", ex.GetType().Name);
        }
    }
}
