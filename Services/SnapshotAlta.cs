using MecaniCar360.Data;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services;

/// <summary>
/// Instantánea de lo que una alta confirmó, leída de la base (sin rastreo) dentro de la propia transacción del alta.
/// La compensación por un fallo de entrega de credenciales sólo elimina lo que sigue idéntico a esta instantánea:
/// cualquier edición, cambio de rol, de estado, de credencial o actividad posterior la hace conservar la cuenta.
/// </summary>
internal sealed record SnapshotAlta(
    SnapshotAlta.PersonaDatos? Persona, SnapshotAlta.UsuarioDatos Usuario, SnapshotAlta.RolDatos[] Roles, int Eventos)
{
    internal sealed record PersonaDatos(int Id, string? Nombre, string? Apellido, string? Dni, string? Telefono, string? Email, bool Activo);
    internal sealed record UsuarioDatos(int Id, string Username, string EmailLogin, string? PasswordHash, string SecurityStamp, bool Activo, bool PrimerLogin, int PersonaId);
    internal sealed record RolDatos(int RolId, DateTime FechaAlta, DateTime? FechaBaja, int? OtorgadoPorUsuarioId);

    /// <summary>Lee el estado actual desde la base. <paramref name="conPersona"/>: el alta también creó la Persona y su rol.</summary>
    public static async Task<SnapshotAlta?> TomarAsync(MecaniCarContext db, int usuarioId, bool conPersona)
    {
        var u = await db.Usuarios.AsNoTracking().Where(x => x.Id == usuarioId)
            .Select(x => new UsuarioDatos(x.Id, x.Username, x.EmailLogin, x.PasswordHash, x.SecurityStamp, x.Activo, x.PrimerLogin, x.PersonaId))
            .SingleOrDefaultAsync();
        if (u == null) return null;
        PersonaDatos? p = null; RolDatos[] roles = [];
        if (conPersona)
        {
            p = await db.Personas.AsNoTracking().Where(x => x.Id == u.PersonaId)
                .Select(x => new PersonaDatos(x.Id, x.Nombre, x.Apellido, x.Dni, x.Telefono, x.Email, x.Activo)).SingleOrDefaultAsync();
            if (p == null) return null;
            roles = (await db.PersonaRoles.AsNoTracking().Where(r => r.PersonaId == u.PersonaId)
                .Select(r => new RolDatos(r.RolId, r.FechaAlta, r.FechaBaja, r.OtorgadoPorUsuarioId)).ToListAsync())
                .OrderBy(r => r.RolId).ThenBy(r => r.FechaAlta).ToArray();
        }
        var personaId = u.PersonaId;
        // Eventos que mencionan a la cuenta (como actor o como objeto) y sesiones propias: cualquier actividad posterior al
        // alta, incluida la de otro administrador, aumenta este total.
        var eventos = await db.Auditorias.AsNoTracking().CountAsync(a => a.UsuarioId == usuarioId
            || (a.Entidad == "Usuario" && a.EntidadId == usuarioId)
            || (conPersona && a.Entidad == "Persona" && a.EntidadId == personaId))
            + await db.SesionesAuditoria.AsNoTracking().CountAsync(s => s.UsuarioId == usuarioId);
        return new SnapshotAlta(p, u, roles, eventos);
    }

    public bool Equivale(SnapshotAlta? otra) =>
        otra != null && Persona == otra.Persona && Usuario == otra.Usuario && Eventos == otra.Eventos
        && Roles.SequenceEqual(otra.Roles);
}
