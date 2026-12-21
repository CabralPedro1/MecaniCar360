using System.Linq.Expressions;
using MecaniCar360.Data;
using MecaniCar360.Models;
using Microsoft.EntityFrameworkCore;
namespace MecaniCar360.Helpers;

/// <summary>
/// Regla única de elegibilidad técnica: puede figurar como mecánico responsable, tomar o recibir órdenes y
/// ejecutar el trabajo técnico la persona activa con un rol vigente MECANICO o ADMIN con cuenta activa (sin ella no puede trabajar la orden). El ADMIN ejerce como mecánico
/// sin necesitar el rol MECANICO; CAJA, STOCK y CLIENTE no adquieren esta facultad. No concede patentes: la
/// autorización por patente, la asignación directa (sólo ADMIN) y la titularidad del cliente se verifican aparte.
/// La combinación vigente con CLIENTE (dato inválido según <see cref="ReglaExclusividadCliente"/>) excluye la elegibilidad,
/// igual que en la resolución de autorizaciones de <c>PermisoService</c>; se expresa traducible a SQL.
/// </summary>
public static class ElegibilidadTecnica
{
    public static readonly Expression<Func<PersonaRol, bool>> RolTecnicoVigente = pr =>
        pr.FechaBaja == null && pr.Rol.Activo &&
        (pr.Rol.Nombre == RolesSistema.MECANICO || pr.Rol.Nombre == RolesSistema.ADMIN) &&
        pr.Persona.Usuario != null && pr.Persona.Usuario.Activo &&
        !pr.Persona.Roles.Any(x => x.FechaBaja == null && (x.Rol.EsRolCliente || x.Rol.Nombre == RolesSistema.CLIENTE));

    public static Task<bool> EsElegibleAsync(MecaniCarContext contexto, int personaId) =>
        contexto.PersonaRoles.Where(pr => pr.PersonaId == personaId && pr.Persona.Activo)
            .AnyAsync(RolTecnicoVigente);
}
