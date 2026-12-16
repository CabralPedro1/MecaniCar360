using System.Data;
using MecaniCar360.Helpers;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services;

// Cambio del correo de acceso de un CLIENTE por autoservicio con verificación del nuevo correo (alternativa B).
// ADMIN y CAJA no tienen camino para modificar el correo de acceso de un CLIENTE (UsuarioService.EditarAsync lo rechaza).
public sealed partial class SeguridadClienteService
{
    public const string RespuestaCambioEmail = "Si el correo puede usarse, enviamos un enlace de confirmación a esa dirección. Su correo actual sigue vigente hasta que lo confirme.";
    public const string IdentidadNoVerificada = "No se pudo verificar su identidad.";
    private static readonly TimeSpan VigenciaCambioEmail = TimeSpan.FromMinutes(30);

    private Uri? UrlBaseSegura() =>
        Uri.TryCreate(config["Invitaciones:UrlBase"], UriKind.Absolute, out var b) && string.IsNullOrEmpty(b.UserInfo) &&
        string.IsNullOrEmpty(b.Query) && string.IsNullOrEmpty(b.Fragment) &&
        (b.Scheme == "https" || (ambiente.IsDevelopment() && b.Scheme == "http" && b.IsLoopback)) ? b : null;

    public async Task<ServiceResult> SolicitarCambioEmailAsync(CambiarEmailClienteViewModel vm, int actor)
    {
        var nuevo = IdentificadorCuenta.Normalizar(vm.NuevoEmail);
        if (!IdentificadorCuenta.EmailValido(nuevo) || nuevo.Length > 100) return ServiceResult.Error("Ingrese un correo válido.");
        if (!Disponible()) return ServiceResult.Error(IdentidadNoVerificada);
        var previo = await ClienteAsync(actor);
        if (previo == null || !await habilitado.EstaHabilitadoAsync(previo.PersonaId)) return ServiceResult.Error("Acceso denegado.");
        // Reautenticación: contraseña actual. Los fallos cuentan para el bloqueo temporal (SEG-04) y no revelan nada más.
        if (bloqueo != null && await bloqueo.EstaBloqueadoAsync(actor)) return ServiceResult.Error(IdentidadNoVerificada);
        var hashActual = await db.Usuarios.AsNoTracking().Where(u => u.Id == actor).Select(u => u.PasswordHash).SingleAsync();
        if (string.IsNullOrEmpty(hashActual)) return ServiceResult.Error("Para cambiar el correo primero agregue una contraseña a su cuenta.");
        bool correcta;
        try { correcta = BCrypt.Net.BCrypt.Verify(vm.PasswordActual ?? "", hashActual); }
        catch (Exception ex) when (ex is BCrypt.Net.SaltParseException or ArgumentException or FormatException) { correcta = false; }
        if (!correcta)
        {
            if (bloqueo != null) await bloqueo.RegistrarFalloAsync(actor);
            await RegistrarEventoAsync("CLIENTE_EMAIL_RECHAZADO", actor, "Reautenticación fallida en solicitud de cambio de correo.");
            return ServiceResult.Error(IdentidadNoVerificada);
        }
        var baseUri = UrlBaseSegura();
        if (baseUri == null) { logger.LogWarning("Cambio de correo no emitido: URL base inválida."); return ServiceResult.Ok(RespuestaCambioEmail); }

        string token; string hash; string? nombre;
        var originales = Capturar(); var confirmado = false;
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            await BloquearPersonaAsync(previo.PersonaId);
            var u = await ClienteAsync(actor);
            if (u == null) return ServiceResult.Ok(RespuestaCambioEmail);
            nombre = u.Persona?.Nombre;
            var clave = IdentificadorCuenta.ClaveEmailInvariante(nuevo);
            // Respuesta neutra: misma dirección, correo ya usado por otra cuenta o enfriamiento activo no se distinguen.
            var enUso = IdentificadorCuenta.ClaveEmailInvariante(u.EmailLogin) == clave ||
                await db.Usuarios.AnyAsync(x => x.EmailLogin.Trim().ToUpper() == clave);
            var cambio = await db.CambiosEmailCliente.SingleOrDefaultAsync(c => c.UsuarioId == actor);
            if (cambio != null) await db.Entry(cambio).ReloadAsync();
            var ahora = DateTime.UtcNow;
            if (enUso)
            {
                AuditoriaService.RegistrarEmailCliente(db, "CLIENTE_EMAIL_RECHAZADO", actor, actor, "Solicitud de cambio de correo no admitida.");
                await db.SaveChangesAsync(); await tx.CommitAsync(); confirmado = true;
                return ServiceResult.Ok(RespuestaCambioEmail);
            }
            if (!EmisionCorreoCuenta.PuedeReemitir(cambio?.FechaCreacion, ahora)) return ServiceResult.Ok(RespuestaCambioEmail);
            token = TokenInvitacion.Generar(); hash = TokenInvitacion.Hash(token);
            if (cambio == null) { cambio = new() { UsuarioId = actor }; db.CambiosEmailCliente.Add(cambio); }
            cambio.NuevoEmail = nuevo; cambio.TokenHash = hash; cambio.StampHash = TokenInvitacion.Hash(u.SecurityStamp);
            cambio.FechaCreacion = ahora; cambio.FechaExpiracion = ahora + VigenciaCambioEmail;
            cambio.FechaConsumida = null; cambio.FechaInvalidacion = null;   // reemplazar el hash invalida el enlace anterior
            AuditoriaService.RegistrarEmailCliente(db, "CLIENTE_EMAIL_SOLICITADO", actor, actor, "Solicitud de cambio de correo de acceso.");
            await db.SaveChangesAsync(); await tx.CommitAsync(); confirmado = true;
        }
        catch (Exception ex) when (ex is DbUpdateException or Microsoft.Data.SqlClient.SqlException)
        {
            logger.LogWarning("No se pudo registrar el cambio de correo. Tipo: {Tipo}.", ex.GetType().Name);
            return ServiceResult.Ok(RespuestaCambioEmail);
        }
        finally { Restaurar(originales, confirmado); }
        if (!confirmado) return ServiceResult.Ok(RespuestaCambioEmail);
        try
        {
            var url = new Uri(new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/"), "SeguridadCliente/ConfirmarEmail").AbsoluteUri + "#" + token;
            await correo.EnviarPlantillaAsync(nuevo, "Confirmar nuevo correo MecaniCar", PlantillaCorreo.Construir(
                "Confirmá tu nuevo correo de acceso", nombre,
                ["Recibimos una solicitud para usar esta dirección como correo de acceso de tu cuenta de MecaniCar360."],
                new PlantillaCorreo.Boton("Confirmar nuevo correo", url),
                vencimiento: "El enlace vence en 30 minutos y sólo puede usarse una vez.",
                avisos: ["Si no lo solicitaste, ignorá este correo: tu correo de acceso actual no cambia."]));
            logger.LogInformation(new EventId(4113, "CLIENTE_EMAIL_ENLACE_ENVIADO"), "SMTP aceptó un enlace de cambio de correo.");
        }
        catch (Exception ex)
        {
            logger.LogWarning("No se confirmó el envío del enlace de cambio de correo. Tipo: {Tipo}.", ex.GetType().Name);
            try
            {
                await db.CambiosEmailCliente.Where(c => c.UsuarioId == actor && c.TokenHash == hash && c.FechaConsumida == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.FechaInvalidacion, DateTime.UtcNow));
            }
            catch (Microsoft.Data.SqlClient.SqlException) { logger.LogWarning("No se pudo invalidar el enlace tras el fallo de envío."); }
        }
        return ServiceResult.Ok(RespuestaCambioEmail);
    }

    public async Task<bool> ValidarCambioEmailAsync(string? token)
    {
        if (!TokenInvitacion.FormatoValido(token)) return false;
        var hash = TokenInvitacion.Hash(token!);
        return await ValidarCambioCoreAsync(await db.CambiosEmailCliente.AsNoTracking().SingleOrDefaultAsync(c => c.TokenHash == hash)) != null;
    }

    private async Task<Usuario?> ValidarCambioCoreAsync(CambioEmailCliente? c)
    {
        if (c == null || c.FechaConsumida != null || c.FechaInvalidacion != null || c.FechaExpiracion <= DateTime.UtcNow) return null;
        var u = await ClienteAsync(c.UsuarioId);
        return u != null && await habilitado.EstaHabilitadoAsync(u.PersonaId) && c.StampHash == TokenInvitacion.Hash(u.SecurityStamp) ? u : null;
    }

    public async Task<ServiceResult> ConfirmarCambioEmailAsync(string? token)
    {
        if (!TokenInvitacion.FormatoValido(token) || !Disponible()) return ServiceResult.Error(EnlaceNoValido);
        var hash = TokenInvitacion.Hash(token!);
        var loc = await db.CambiosEmailCliente.AsNoTracking().Where(c => c.TokenHash == hash)
            .Select(c => new { c.UsuarioId, c.Usuario.PersonaId }).SingleOrDefaultAsync();
        if (loc == null) return ServiceResult.Error(EnlaceNoValido);
        var originales = Capturar(); var confirmado = false; string anterior = ""; string? nombre = null;
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            await BloquearPersonaAsync(loc.PersonaId);
            var u = await db.Usuarios.Include(x => x.Persona).SingleAsync(x => x.Id == loc.UsuarioId);
            await db.Entry(u).ReloadAsync();
            var c = await db.CambiosEmailCliente.SingleOrDefaultAsync(x => x.UsuarioId == u.Id);
            if (c != null) await db.Entry(c).ReloadAsync();
            if (c?.TokenHash != hash || await ValidarCambioCoreAsync(c) == null) return ServiceResult.Error(EnlaceNoValido);
            var clave = IdentificadorCuenta.ClaveEmailInvariante(c.NuevoEmail);
            if (await db.Usuarios.AnyAsync(x => x.Id != u.Id && x.EmailLogin.Trim().ToUpper() == clave))
            {
                c.FechaInvalidacion = DateTime.UtcNow;
                AuditoriaService.RegistrarEmailCliente(db, "CLIENTE_EMAIL_RECHAZADO", u.Id, null, "Confirmación rechazada: el correo ya no está disponible.");
                await db.SaveChangesAsync(); await tx.CommitAsync(); confirmado = true;
                return ServiceResult.Error(EnlaceNoValido);
            }
            anterior = u.EmailLogin; nombre = u.Persona?.Nombre;
            u.EmailLogin = c.NuevoEmail;
            u.SecurityStamp = Guid.NewGuid().ToString("N");   // invalida sesiones y enlaces emitidos con el estado anterior
            var ahora = DateTime.UtcNow;
            c.FechaConsumida = ahora;
            // El enlace consumido demuestra el acceso al nuevo buzón: se registra como la prueba de correo verificado que ya usa
            // ClienteHabilitadoService (invitación consumida con ese destino); sin ella el cliente quedaría deshabilitado.
            db.InvitacionesCliente.Add(new InvitacionCliente { PersonaId = u.PersonaId, EmailDestino = c.NuevoEmail, TokenHash = c.TokenHash,
                FechaCreacion = c.FechaCreacion, FechaExpiracion = c.FechaExpiracion, FechaConsumida = ahora });
            foreach (var e in await db.EnlacesPasswordCliente.Where(e => e.UsuarioId == u.Id && e.FechaConsumida == null && e.FechaInvalidacion == null).ToListAsync())
                e.FechaInvalidacion = ahora;
            AuditoriaService.RegistrarEmailCliente(db, "CLIENTE_EMAIL_CONFIRMADO", u.Id, null, "Correo de acceso actualizado mediante enlace verificado.");
            await db.SaveChangesAsync(); await tx.CommitAsync(); confirmado = true;
        }
        catch (Exception ex) when (ex is DbUpdateException or Microsoft.Data.SqlClient.SqlException)
        {
            return ServiceResult.Error("No se pudo completar la operación. Solicite otro enlace.");
        }
        finally { Restaurar(originales, confirmado); }
        if (anterior.Length == 0) return ServiceResult.Error(EnlaceNoValido);
        try
        {
            await correo.EnviarPlantillaAsync(anterior, "Se cambió tu correo de acceso MecaniCar", PlantillaCorreo.Construir(
                "Cambió tu correo de acceso", nombre,
                ["El correo de acceso de tu cuenta de MecaniCar360 fue reemplazado por otro. Desde ahora esta dirección ya no inicia sesión."],
                avisos: ["Si no fuiste vos, comunicate con el taller de inmediato."]));
        }
        catch (Exception ex) { logger.LogWarning("No se confirmó el aviso al correo anterior. Tipo: {Tipo}.", ex.GetType().Name); }
        return ServiceResult.Ok("Correo de acceso actualizado. Inicie sesión nuevamente con la nueva dirección.");
    }

    private async Task RegistrarEventoAsync(string accion, int usuarioId, string descripcion)
    {
        try
        {
            AuditoriaService.RegistrarEmailCliente(db, accion, usuarioId, usuarioId, descripcion);
            await db.SaveChangesAsync();
        }
        catch (Exception ex) when (ex is DbUpdateException or Microsoft.Data.SqlClient.SqlException)
        { logger.LogWarning("No se pudo auditar {Accion}. Tipo: {Tipo}.", accion, ex.GetType().Name); }
    }
}
