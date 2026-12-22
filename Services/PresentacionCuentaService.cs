using MecaniCar360.Data;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services;

public sealed record PresentacionCuenta(string Nombre, bool PasswordLocal, bool PuedeGestionarPassword = false, bool EsClienteHabilitado = false, string Perfil = "Mi cuenta");
public sealed class PresentacionCuentaService(MecaniCarContext db, IdentidadClienteService identidad, ClienteHabilitadoService habilitado)
{
    public Task<bool> EsTecnicoAsync(int actor) =>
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
            cliente, cliente, u.Roles.Count == 1 ? u.Roles[0] switch
            {
                "MECANICO" => "Mecánico",
                "CLIENTE" => "Cliente",
                "ADMIN" => "Administrador",
                "CAJA" => "Caja",
                "STOCK" => "Depósito",
                _ => "Mi cuenta"
            } : "Mi cuenta");
    }
}
