using MecaniCar360.Models;
using Microsoft.EntityFrameworkCore;
namespace MecaniCar360.Data.Integridad;

internal static class ValidacionSesionesAuditoria
{
    internal static bool Compatible(Auditoria evento, SesionAuditoria? sesion) =>
        sesion != null && sesion.Id == evento.SesionAuditoriaId && sesion.UsuarioId == evento.UsuarioId && sesion.CierreUtc == null;

    internal static async Task VerificarAsync(MecaniCarContext db, CancellationToken ct)
    {
        var eventos = db.ChangeTracker.Entries<Auditoria>()
            .Where(e => e.State == EntityState.Added && e.Entity.SesionAuditoriaId.HasValue).Select(e => e.Entity).ToList();
        foreach (var grupo in eventos.GroupBy(a => a.SesionAuditoriaId))
        {
            var nueva = db.ChangeTracker.Entries<SesionAuditoria>().Where(e => e.State == EntityState.Added)
                .Select(e => e.Entity).SingleOrDefault(s => s.Id == grupo.Key);
            // Bajo el bloqueo global, leer la versión persistida evita carreras con logout.
            var sesion = nueva ?? await db.SesionesAuditoria.AsNoTracking().SingleOrDefaultAsync(s => s.Id == grupo.Key, ct);
            if (grupo.Any(a => !Compatible(a, sesion)))
                throw new UnauthorizedAccessException("Sesión de auditoría no vigente o de otro usuario.");
        }
    }
}
