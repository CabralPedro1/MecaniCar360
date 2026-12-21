using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using Microsoft.EntityFrameworkCore;
namespace MecaniCar360.Services;

public sealed record RolPermisosFila(string Rol, bool Activo, bool BypassTotal, List<string> Familias, List<string> Patentes)
{
    /// <summary>Patentes efectivas del rol agrupadas por familia (no incluye el acceso total de ADMIN).</summary>
    public SortedDictionary<string, List<string>> PorFamilia { get; init; } = new();
}
public sealed record PersonaPermisosFila(int PersonaId, string Nombre, string? Usuario, bool CuentaActiva, bool EsAdmin, List<string> Roles, List<string> Patentes)
{
    /// <summary>Origen de lo heredado y excepciones individuales de la persona (misma resolución que la autorización).</summary>
    public PermisoService.DetallePermisosPersona? Detalle { get; init; }
}
public sealed class ConsultaPermisosViewModel
{
    public List<RolPermisosFila> Roles { get; set; } = new();
    public PersonaPermisosFila? Persona { get; set; }
}

/// Consulta de SOLO LECTURA de la relación persona → rol → familias → patentes. No modifica nada ni amplía permisos.
public sealed class ConsultaPermisosService(MecaniCarContext db, PermisoService permisos)
{
    public async Task<ServiceResult<ConsultaPermisosViewModel>> ConsultarAsync(int actor, int? personaId)
    {
        if (!await permisos.EsAdministradorAsync(actor) || !await permisos.TienePermisoAsync(actor, "USUARIO_VER"))
            return ServiceResult<ConsultaPermisosViewModel>.Error("Acceso denegado.");
        var vm = new ConsultaPermisosViewModel();
        var roles = await db.Roles.AsNoTracking().OrderBy(r => r.Nombre).Select(r => new { r.Id, r.Nombre, r.Activo }).ToListAsync();
        foreach (var r in roles)
        {
            var familias = await db.RolFamilias.AsNoTracking().Where(rf => rf.RolId == r.Id).Select(rf => rf.Familia.Nombre).OrderBy(n => n).ToListAsync();
            var admin = r.Nombre == RolesSistema.ADMIN;
            var patentes = admin
                ? await db.Patentes.AsNoTracking().Where(p => p.Activo).Select(p => p.Nombre).OrderBy(n => n).ToListAsync()
                : await permisos.ObtenerPatentesDeRolesAsync(new[] { r.Id });
            var porFamilia = await permisos.ObtenerPatentesPorFamiliaDeRolAsync(r.Id);
            vm.Roles.Add(new(r.Nombre, r.Activo, admin, familias, patentes) { PorFamilia = porFamilia });
        }
        if (personaId.HasValue)
        {
            var p = await db.Personas.AsNoTracking().Where(x => x.Id == personaId)
                .Select(x => new { x.Id, x.Nombre, x.Apellido, Usuario = x.Usuario == null ? null : new { x.Usuario.Id, x.Usuario.Username, x.Usuario.Activo } }).SingleOrDefaultAsync();
            if (p == null) return ServiceResult<ConsultaPermisosViewModel>.Error("La persona no existe.");
            var rolesVigentes = await db.PersonaRoles.AsNoTracking().Where(pr => pr.PersonaId == p.Id && pr.FechaBaja == null && pr.Rol.Activo)
                .Select(pr => pr.Rol.Nombre).OrderBy(n => n).ToListAsync();
            // Misma resolución que la autorización: exige persona y cuenta activas, rol ADMIN vigente y ausencia de combinación con CLIENTE.
            var esAdmin = p.Usuario != null && await permisos.EsAdministradorAsync(p.Usuario.Id);
            // Permisos efectivos reales de la cuenta (incluye el bypass ADMIN y las reglas de CLIENTE pendiente).
            var efectivos = p.Usuario == null ? new List<string>() : (await permisos.ObtenerPatentesAsync(p.Usuario.Id)).OrderBy(n => n).ToList();
            var detalle = await permisos.ResolverDetalleAsync(p.Id);
            vm.Persona = new(p.Id, $"{p.Apellido}, {p.Nombre}", p.Usuario?.Username, p.Usuario?.Activo == true, esAdmin, rolesVigentes, efectivos) { Detalle = detalle };
        }
        return ServiceResult<ConsultaPermisosViewModel>.Ok(vm);
    }
}
