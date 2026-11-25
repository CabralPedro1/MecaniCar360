using System.Security.Cryptography;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Services;
using Microsoft.EntityFrameworkCore;
namespace MecaniCar360.E2E;

public sealed record E2ECredential(string Profile, string Username, string Password);
public static class E2EAccounts
{
    public static readonly string[] Profiles = ["ADMIN","CAJA","MECANICO","STOCK","CLIENTE_A","CLIENTE_B"];
    public static E2ECredential[] Generate() => Profiles.Select(p => new E2ECredential(p,
        "e2e" + Guid.NewGuid().ToString("N"), "E2e!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(20)))).ToArray();

    // Preparation API only. No HTTP endpoint, no startup invocation, no migration/seed.
    // Caller must deliver the returned credentials through a private local channel, never a log.
    public static async Task<E2ECredential[]> PrepareAsync(E2ETarget target, bool explicitlyAuthorized)
    {
        if (!explicitlyAuthorized || Environment.GetEnvironmentVariable("MC360_E2E_PREPARE") != "1")
            throw new InvalidOperationException("Account preparation not authorized.");
        await target.CheckAsync(restricted:false);
        await using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(target.Connection).Options);
        if ((await db.Database.GetPendingMigrationsAsync()).Any() || db.Database.HasPendingModelChanges() ||
            !(await new IntegridadService(db).VerificarAsync()).EsValida)
            throw new InvalidOperationException("Prepare schema/roles/integrity separately first.");
        var label = "TEST_E2E_" + target.RunId;
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        if (await db.Personas.AnyAsync(p => p.Apellido == label)) throw new InvalidOperationException("E2E accounts already exist; no reuse.");
        var roles = await db.Roles.Where(r=>r.Activo).ToDictionaryAsync(r=>r.Nombre);
        if (new[]{"ADMIN","CAJA","MECANICO","STOCK","CLIENTE"}.Any(r=>!roles.ContainsKey(r)))
            throw new InvalidOperationException("Missing existing roles; no implicit seed.");
        var credentials = Generate(); Usuario? admin = null;
        foreach (var c in credentials)
        {
            var email = c.Username + "@example.invalid";
            var person = new Persona { Nombre="E2E",Apellido=label,Dni="9"+RandomNumberGenerator.GetInt32(10000000,99999999),Telefono="1123456789",Email=email,Activo=true };
            person.Roles.Add(new PersonaRol { Rol=roles[c.Profile.StartsWith("CLIENTE_") ? "CLIENTE" : c.Profile] });
            var user = new Usuario { Persona=person,Username=c.Username,EmailLogin=email,PasswordHash=BCrypt.Net.BCrypt.HashPassword(c.Password),Activo=true,PrimerLogin=false };
            db.Usuarios.Add(user); await db.SaveChangesAsync();
            if (c.Profile == "ADMIN") admin=user;
            if (c.Profile.StartsWith("CLIENTE_"))
            {
                var now=DateTime.UtcNow; var created=now.AddHours(-1);
                db.InvitacionesCliente.Add(new InvitacionCliente { PersonaId=person.Id,EmailDestino=email,
                    TokenHash=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),FechaCreacion=created,
                    FechaExpiracion=created.AddHours(48),FechaConsumida=now,EmitidaPorUsuarioId=admin!.Id });
            }
        }
        await db.SaveChangesAsync();
        if (!(await new IntegridadService(db).VerificarAsync()).EsValida) throw new InvalidOperationException("Fixture integrity failed.");
        await tx.CommitAsync(); return credentials;
    }
}
