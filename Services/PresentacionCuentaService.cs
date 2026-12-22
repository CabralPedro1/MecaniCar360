using MecaniCar360.Data;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services;

public sealed record PresentacionCuenta(string Nombre, bool PasswordLocal, bool PuedeGestionarPassword = false, bool EsClienteHabilitado = false, string Perfil = "Mi cuenta");
public class PresentacionCuentaService(MecaniCarContext db, IdentidadClienteService identidad, ClienteHabilitadoService habilitado)
{
    public virtual Task<bool> EsTecnicoAsync(int actor) =>
        db.PersonaRoles.Where(pr => pr.Persona.Activo && pr.Persona.Usuario!.Id == actor)
            .AnyAsync(Helpers.ElegibilidadTecnica.RolTecnicoVigente);

    public async Task<PresentacionCuenta> ObtenerAsync(int actor)
    {
        var u = await db.Usuarios.AsNoTracking().Where(u => u.Id == actor && u.Activo && u.Persona.Activo)
            .Select(u => new { u.Persona.Nombre, u.Persona.Apellido, u.PasswordHash, u.PersonaId,
                Roles = u.Persona.Roles.Where(r => r.FechaBaja == null && r.Rol.Activo)
                    .Select(r => r.Rol.Nombre).ToList() }).SingleOrDefaultAsync();
        if (u == null) return new("Cuenta", false, false);
        var nombre = $"{u.Nombre} {u.Apellido}".Trim();
        var password = ClienteHabilitadoService.CredencialEstablecida(u.PasswordHash);
        var cliente = await identidad.ExclusivamenteClienteAsync(u.PersonaId) && await habilitado.EstaHabilitadoAsync(u.PersonaId);
        return new(nombre.Length == 0 ? "Mi cuenta" : nombre, password,
            cliente, cliente, PerfilVisible(u.Roles));
    }

    // Una persona puede tener varios roles internos: se muestran todos (hasta dos) para no ocultar su alcance real.
    internal static string PerfilVisible(IReadOnlyCollection<string> roles)
    {
        static string Nombre(string rol) => rol switch
        {
            "MECANICO" => "Mecánico",
            "CLIENTE" => "Cliente",
            "ADMIN" => "Administrador",
            "CAJA" => "Caja",
            "STOCK" => "Depósito",
            _ => rol
        };
        var orden = new[] { "ADMIN", "CAJA", "MECANICO", "STOCK", "CLIENTE" };
        var nombres = roles.Distinct().OrderBy(r => Array.IndexOf(orden, r) is var i && i < 0 ? int.MaxValue : i).Select(Nombre).ToList();
        return nombres.Count switch
        {
            0 => "Mi cuenta",
            <= 2 => string.Join(" · ", nombres),
            _ => $"{nombres[0]} · {nombres[1]} +{nombres.Count - 2}"
        };
    }
}
