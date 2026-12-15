using System.ComponentModel.DataAnnotations;
using System.Data;
using MecaniCar360.Helpers;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using MecaniCar360.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services;

public sealed class AltaPersonalService
{
    private readonly MecaniCarContext _db;
    private readonly PermisoService _permisos;
    private readonly PersonaService _personas;
    private readonly UsuarioService _usuarios;
    private readonly AuditoriaService _auditoria;

    public AltaPersonalService(MecaniCarContext db, PermisoService permisos, PersonaService personas,
        UsuarioService usuarios, AuditoriaService auditoria)
        => (_db, _permisos, _personas, _usuarios, _auditoria) = (db, permisos, personas, usuarios, auditoria);

    public async Task<bool> PuedeCrearAsync(int actorId) =>
        await _permisos.TienePermisoAsync(actorId, "PERSONA_CREAR") &&
        await _permisos.TienePermisoAsync(actorId, "USUARIO_CREAR") &&
        await _permisos.TienePermisoAsync(actorId, "ROL_MODIFICAR") &&
        // UsuarioService reserva actualmente las altas internas al administrador efectivo.
        await _permisos.EsAdministradorAsync(actorId);

    private IQueryable<Rol> RolesInternos() => _db.Roles.Where(r => r.Activo &&
        (r.Nombre == RolesSistema.ADMIN || r.Nombre == RolesSistema.MECANICO ||
         r.Nombre == RolesSistema.CAJA || r.Nombre == RolesSistema.STOCK));

    public async Task<ServiceResult<List<Rol>>> ObtenerRolesAsync(int actorId)
    {
        if (!await PuedeCrearAsync(actorId)) return ServiceResult<List<Rol>>.Error("Acceso denegado.");
        return ServiceResult<List<Rol>>.Ok(await RolesInternos().AsNoTracking().OrderBy(r => r.Nombre).ToListAsync());
    }

    public async Task<ServiceResult> CrearAsync(NuevoPersonalViewModel model, int actorId)
    {
        if (!await PuedeCrearAsync(actorId)) return ServiceResult.Error("No puede crear personal.");
        var errores = new List<ValidationResult>();
        if (!Validator.TryValidateObject(model, new ValidationContext(model), errores, true))
            return ServiceResult.Error("Revise los datos obligatorios, sus longitudes y los emails.");

        // Este coordinador es dueño exclusivo de la transacción y de sus cambios.
        if (_db.Database.CurrentTransaction != null || _db.ChangeTracker.HasChanges())
            return ServiceResult.Error("No se puede iniciar el alta con otra operación pendiente.");

        var entidadesPrevias = _db.ChangeTracker.Entries().Select(e => e.Entity).ToHashSet(ReferenceEqualityComparer.Instance);
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var confirmado = false;
        (int UsuarioId, int PersonaId, string? Nombre, string Email, string Username, string Password)? creado = null;
        try
        {
            if (!await PuedeCrearAsync(actorId)) return ServiceResult.Error("No puede crear personal.");
            var rol = await RolesInternos().SingleOrDefaultAsync(r => r.Id == model.RolId);
            if (rol == null) return ServiceResult.Error("Seleccione un rol interno activo válido.");
            if (await _personas.ExisteDniAsync(model.Dni)) return ServiceResult.Error("Ya existe una persona con ese DNI.");
            var username = IdentificadorCuenta.Normalizar(model.Username);
            var emailLogin = IdentificadorCuenta.Normalizar(model.EmailLogin);
            if (!IdentificadorCuenta.UsernameValido(username) || !IdentificadorCuenta.EmailValido(emailLogin))
                return ServiceResult.Error("Usuario o email no validos; el usuario no admite @.");
            if (await _usuarios.ExisteUsernameAsync(username)) return ServiceResult.Error("Ya existe un usuario con ese nombre.");
            if (await _usuarios.ExisteEmailAsync(emailLogin)) return ServiceResult.Error("Ya existe un usuario con ese email.");

            var persona = new Persona
            {
                Nombre = model.Nombre.Trim(), Apellido = model.Apellido.Trim(), Dni = MecaniCar360.Helpers.DniPersona.Normalizar(model.Dni),
                Telefono = model.Telefono?.Trim(), Email = model.Email?.Trim(), Activo = true
            };
            var password = UsuarioService.GenerarContraseñaTemporal();
            var usuario = new Usuario
            {
                Persona = persona, Username = username, EmailLogin = emailLogin,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(password), PrimerLogin = true,
                SecurityStamp = Guid.NewGuid().ToString("N"), Activo = true, FechaCreacion = DateTime.Now
            };
            persona.Roles.Add(new PersonaRol { Rol = rol, FechaAlta = DateTime.Now, OtorgadoPorUsuarioId = actorId });
            _db.Usuarios.Add(usuario);
            await _db.SaveChangesAsync();
            _auditoria.RegistrarOperacion("PERSONA_CREADA", "Persona", persona.Id, actorId);
            _auditoria.RegistrarOperacion("ROL_ASIGNADO", "Persona", persona.Id, actorId, $"Rol #{rol.Id}.");
            _auditoria.RegistrarOperacion("USUARIO_CREADO", "Usuario", usuario.Id, actorId);
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
            confirmado = true;
            creado = (usuario.Id, persona.Id, persona.Nombre, emailLogin, username, password);
        }
        catch
        {
            return ServiceResult.Error("No se pudo completar el alta y envío de credenciales. Revise los datos o intente nuevamente.");
        }
        finally
        {
            if (!confirmado)
            {
                try { await transaction.RollbackAsync(); }
                finally
                {
                    foreach (var entry in _db.ChangeTracker.Entries().Where(e => !entidadesPrevias.Contains(e.Entity)).ToList())
                        entry.State = EntityState.Detached;
                }
            }
        }

        // La red (SMTP) no se espera con la transacción abierta ni con bloqueos de la base. Si el envío falla,
        // se ejecuta una operación COMPENSATORIA (no un rollback de la transacción ya confirmada).
        if (creado is not { } c) return ServiceResult.Error("No se pudo completar el alta y envío de credenciales. Revise los datos o intente nuevamente.");
        try
        {
            await _usuarios.EnviarCredencialesAsync(c.Email, c.Username, c.Password, c.Nombre);
            return ServiceResult.Ok("El personal fue creado correctamente y se enviaron las credenciales de acceso.");
        }
        catch
        {
            return await RevertirAltaAsync(c.UsuarioId, c.PersonaId, actorId, c.Password);
        }
    }

    private async Task<ServiceResult> RevertirAltaAsync(int usuarioId, int personaId, int actorId, string passwordEmitida)
    {
        const string mensaje = "No se pudo completar el alta y envío de credenciales. Revise los datos o intente nuevamente.";
        try
        {
            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var usuario = await _db.Usuarios.FirstOrDefaultAsync(u => u.Id == usuarioId && u.PersonaId == personaId);
            var persona = await _db.Personas.FirstOrDefaultAsync(p => p.Id == personaId);
            // Sólo se revierte lo que sigue siendo el alta recién hecha: sin primer ingreso completado ni otros vínculos.
            // También debe seguir intacta: activa, con la credencial emitida y con el único rol del alta (si fue modificada
            // legítimamente después, no se elimina).
            if (usuario == null || persona == null || !usuario.PrimerLogin || !usuario.Activo || !persona.Activo ||
                !BCrypt.Net.BCrypt.Verify(passwordEmitida, usuario.PasswordHash) ||
                await _db.PersonaRoles.CountAsync(r => r.PersonaId == personaId) != 1 ||
                await _db.Auditorias.AnyAsync(a => a.UsuarioId == usuarioId))
            { await tx.RollbackAsync(); return ServiceResult.Error("La cuenta se creó pero no se pudieron entregar las credenciales. Contacte a un administrador antes de reintentar."); }
            _db.PersonaRoles.RemoveRange(await _db.PersonaRoles.Where(r => r.PersonaId == personaId).ToListAsync());
            _db.Usuarios.Remove(usuario);
            _db.Personas.Remove(persona);
            _auditoria.RegistrarOperacion("USUARIO_ALTA_REVERTIDA", "Usuario", usuarioId, actorId, "Credenciales no entregadas; alta de personal revertida.");
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return ServiceResult.Error(mensaje);
        }
        catch
        {
            _db.ChangeTracker.Clear();
            return ServiceResult.Error("La cuenta se creó pero no se pudieron entregar las credenciales. Contacte a un administrador antes de reintentar.");
        }
    }
}
