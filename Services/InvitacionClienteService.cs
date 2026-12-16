using System.Data;
using System.Net;
using MecaniCar360.Data;
using MecaniCar360.Helpers;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.ViewModels;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services;

public sealed class InvitacionClienteService(MecaniCarContext db, PermisoService permisos,
    AuditoriaService auditoria, EmailService correo, IConfiguration config,
    IWebHostEnvironment ambiente, ILogger<InvitacionClienteService> logger,
    ClienteHabilitadoService habilitacion, AutorregistroOpciones? opcionesAutorregistro = null, TimeProvider? reloj = null)
{
    private readonly AutorregistroOpciones autorregistro = opcionesAutorregistro ?? AutorregistroOpciones.Predeterminadas;
    private DateTime Ahora => (reloj ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    public const string InvitacionNoDisponible = "La invitacion no esta disponible. Solicite una nueva al taller.";

    private async Task<bool> PuedeEmitirAsync(int actor) =>
        await permisos.TienePermisoAsync(actor, "USUARIO_CREAR") &&
        await permisos.TienePermisoAsync(actor, "PERSONA_VER");
    private bool ContextoDisponible() => db.Database.CurrentTransaction == null && !db.ChangeTracker.HasChanges();

    // Orden comun: Persona (UPDLOCK,HOLDLOCK) -> rol/Usuario -> invitaciones.
    // Toda escritura de invitaciones para una Persona comparte este mutex, incluso reenvio y fallo SMTP.
    internal Task<Persona?> BloquearPersonaAsync(int id) => db.Personas.FromSqlInterpolated(
        $"SELECT * FROM [Personas] WITH (UPDLOCK,HOLDLOCK) WHERE [Id] = {id}")
        .AsNoTracking().SingleOrDefaultAsync();

    internal async Task<bool> ElegibleAsync(Persona? persona) => persona?.Activo == true &&
        IdentificadorCuenta.EmailValido(persona.Email) && await new IdentidadClienteService(db).ExclusivamenteClienteAsync(persona.Id) &&
        !await db.Usuarios.AnyAsync(u => u.PersonaId == persona.Id);

    internal static bool Vigente(InvitacionCliente i, Persona p, DateTime ahora) =>
        i.FechaConsumida == null && i.FechaInvalidacion == null && ahora < i.FechaExpiracion &&
        string.Equals(IdentificadorCuenta.Normalizar(p.Email), i.EmailDestino, StringComparison.OrdinalIgnoreCase);

    internal Task<int> InvalidarAsync(int personaId, DateTime ahora) => db.InvitacionesCliente
        .Where(i => i.PersonaId == personaId && i.FechaConsumida == null && i.FechaInvalidacion == null)
        .ExecuteUpdateAsync(s => s.SetProperty(i => i.FechaInvalidacion, ahora));

    public async Task<ServiceResult<EstadoCuentaCliente>> ObtenerEstadoAsync(int personaId, int actor)
    {
        if (!await permisos.TienePermisoAsync(actor, "PERSONA_VER"))
            return ServiceResult<EstadoCuentaCliente>.Error("Acceso denegado.");
        var p = await db.Personas.AsNoTracking().SingleOrDefaultAsync(p => p.Id == personaId);
        if (p == null) return ServiceResult<EstadoCuentaCliente>.Error("Persona no disponible.");
        var tiene = await db.Usuarios.AnyAsync(u => u.PersonaId == personaId);
        var elegible = await ElegibleAsync(p);
        var pendientes = await db.InvitacionesCliente.AsNoTracking().Where(i => i.PersonaId == personaId &&
            i.FechaConsumida == null && i.FechaInvalidacion == null && i.FechaExpiracion > Ahora).ToListAsync();
        var ultima = await db.InvitacionesCliente.AsNoTracking().Where(i => i.PersonaId == personaId)
            .OrderByDescending(i => i.Id).Select(i => new { i.EmitidaPorUsuarioId,
                Username = i.EmitidaPorUsuario == null ? null : i.EmitidaPorUsuario.Username }).FirstOrDefaultAsync();
        return ServiceResult<EstadoCuentaCliente>.Ok(new(tiene, await habilitacion.EstaHabilitadoAsync(personaId),
            elegible && await PuedeEmitirAsync(actor), elegible && pendientes.Any(i => Vigente(i, p, Ahora)),
            ultima == null ? null : OrigenInvitacion.Describir(ultima.EmitidaPorUsuarioId, ultima.Username)));
    }

    internal Uri UrlBase()
    {
        if (!Uri.TryCreate(config["Invitaciones:UrlBase"], UriKind.Absolute, out var uri) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) ||
            !(uri.Scheme == "https" || (ambiente.IsDevelopment() && uri.Scheme == "http" && uri.IsLoopback)))
            throw new InvalidOperationException("Configure Invitaciones:UrlBase con HTTPS (HTTP localhost solo en Development).");
        return new Uri(uri.AbsoluteUri.TrimEnd('/') + "/");
    }

    public Task<ServiceResult> EmitirAsync(int personaId, int actor) => EmitirCoreAsync(personaId, actor);

    internal Task<ServiceResult> EmitirPublicaAsync(int personaId) => EmitirCoreAsync(personaId, null);

    private async Task<ServiceResult> EmitirCoreAsync(int personaId, int? actor)
    {
        if (actor.HasValue && !await PuedeEmitirAsync(actor.Value)) return ServiceResult.Error("Acceso denegado.");
        if (!ContextoDisponible()) return ServiceResult.Error("Hay otra operacion pendiente.");
        Uri baseUri;
        try { baseUri = UrlBase(); }
        catch (InvalidOperationException)
        {
            logger.LogWarning(new EventId(4100, "INVITACION_URLBASE_INVALIDA"),
                "Emisión detenida: falta una configuración válida de Invitaciones:UrlBase. No se generó token ni se intentó SMTP.");
            return ServiceResult.Error("Falta una URL publica de activacion valida en Invitaciones:UrlBase.");
        }
        string token;
        InvitacionCliente nueva;
        string? nombreDestino;
        var anteriores = db.ChangeTracker.Entries().Select(e => e.Entity).ToHashSet(ReferenceEqualityComparer.Instance);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var p = await BloquearPersonaAsync(personaId);
            if (!await ElegibleAsync(p)) return ServiceResult.Error("El cliente no es elegible para una invitacion.");
            if (actor.HasValue && !await PuedeEmitirAsync(actor.Value)) return ServiceResult.Error("Acceso denegado.");
            if (!actor.HasValue && !await new IdentidadClienteService(db).ExclusivamenteClienteAsync(personaId))
                return ServiceResult.Error("No disponible.");
            var email = IdentificadorCuenta.Normalizar(p!.Email);
            if (await db.Usuarios.AnyAsync(u => u.EmailLogin == email))
                return ServiceResult.Error("No se puede emitir la invitacion con el email indicado.");
            var reemision = await db.InvitacionesCliente.AnyAsync(i => i.PersonaId == personaId);
            var ahora = Ahora;
            // Un autorregistro pendiente conserva su vencimiento definitivo: ningún reenvío lo extiende.
            var auto = await db.AutorregistrosCliente.AsNoTracking()
                .SingleOrDefaultAsync(a => a.PersonaId == personaId && a.FechaCierre == null);
            if (auto != null && ahora >= auto.FechaVencimiento)
                return ServiceResult.Error("El cliente no es elegible para una invitacion.");
            // SEG-19: un autorregistro pendiente no puede provocar correos ilimitados hacia una dirección ajena durante sus 48 h.
            if (!actor.HasValue && auto != null &&
                await db.InvitacionesCliente.CountAsync(i => i.PersonaId == personaId && i.EmitidaPorUsuarioId == null) >= autorregistro.MaxEnviosPublicos)
                return ServiceResult.Ok("Solicitud recibida. Espere unos minutos antes de solicitar otra invitacion.");
            var ultima = await db.InvitacionesCliente.Where(i => i.PersonaId == personaId)
                .MaxAsync(i => (DateTime?)i.FechaCreacion);
            if (actor.HasValue ? !EmisionCorreoCuenta.PuedeReemitir(ultima, ahora) : ultima.HasValue && ahora - ultima.Value < autorregistro.ReenvioMinimo)
                return ServiceResult.Ok(actor.HasValue ? "Solicitud recibida. Espere un minuto antes de solicitar otra invitacion."
                    : "Solicitud recibida. Espere unos minutos antes de solicitar otra invitacion.");
            token = TokenInvitacion.Generar();
            await InvalidarAsync(personaId, ahora);
            nueva = new InvitacionCliente { PersonaId = personaId, EmailDestino = email,
                TokenHash = TokenInvitacion.Hash(token), FechaCreacion = ahora,
                FechaExpiracion = AutorregistroOpciones.ExpiracionToken(ahora, auto?.FechaVencimiento),
                EmitidaPorUsuarioId = actor };
            nombreDestino = p.Nombre;
            db.InvitacionesCliente.Add(nueva);
            await db.SaveChangesAsync();
            if (actor.HasValue) auditoria.RegistrarOperacion(reemision ? "INVITACION_REEMITIDA" : "INVITACION_EMITIDA",
                "InvitacionCliente", nueva.Id, actor.Value);
            else auditoria.RegistrarOnboarding("INVITACION_PUBLICA_EMITIDA", "InvitacionCliente", nueva.Id);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (Exception ex) when (ex is DbUpdateException or SqlException)
        {
            logger.LogWarning("No se pudo guardar una invitacion. Tipo: {Tipo}", ex.GetType().Name);
            return ServiceResult.Error("No se pudo emitir la invitacion. Reintente.");
        }
        finally { DesvincularNuevas(anteriores); }

        try
        {
            // El token viaja en el fragmento: nunca llega en URL/query a servidor o proxy.
            // La pagina lo retira del historial y lo envia por encabezado GET; el consumo usa POST con antiforgery.
            var enlace = new Uri(baseUri, "ActivacionCliente/Index").AbsoluteUri + "#" + token;
            logger.LogInformation(new EventId(4101, "INVITACION_ENVIO_INICIADO"),
                "Iniciando envío de invitación {InvitacionId}.", nueva.Id);
            await correo.EnviarPlantillaAsync(nueva.EmailDestino, "Activar cuenta MecaniCar", PlantillaCorreo.Construir(
                "Activá tu cuenta de MecaniCar360", nombreDestino,
                ["Recibiste una invitación para activar tu cuenta de MecaniCar360. Al ingresar vas a elegir tu usuario y tu contraseña."],
                new PlantillaCorreo.Boton("Activar mi cuenta", enlace),
                vencimiento: "Este enlace vence el " + FormatoFecha(nueva.FechaExpiracion) + " y sólo puede usarse una vez.",
                avisos: ["Si no esperabas este correo, podés ignorarlo: no se creará ninguna cuenta sin tu confirmación."]));
            logger.LogInformation(new EventId(4102, "INVITACION_SMTP_ACEPTADO"),
                "SMTP aceptó la invitación {InvitacionId}. Esto no confirma entrega al buzón.", nueva.Id);
            return ServiceResult.Ok("Invitacion enviada.");
        }
        catch (Exception ex)
        {
            // SMTP puede tener resultado ambiguo. Se revoca conservadoramente el token incluso si fue entregado.
            // No registrar Message/ToString: el proveedor puede incluir direcciones u otros datos.
            logger.LogWarning(new EventId(4103, "INVITACION_ENVIO_FALLIDO"),
                "No se confirmó el envío de invitación {InvitacionId}. Tipo: {Tipo}; código SMTP: {CodigoSmtp}.",
                nueva.Id, ex.GetType().Name, ex is System.Net.Mail.SmtpException smtp ? (int)smtp.StatusCode : (int?)null);
            try
            {
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                await BloquearPersonaAsync(personaId);
                await db.InvitacionesCliente.Where(i => i.Id == nueva.Id && i.FechaConsumida == null && i.FechaInvalidacion == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(i => i.FechaInvalidacion, Ahora));
                if (actor.HasValue) auditoria.RegistrarOperacion("INVITACION_ENVIO_FALLIDO", "InvitacionCliente", nueva.Id, actor.Value,
                    "No se confirmo el envio. Se solicito invalidar la invitacion.");
                else auditoria.RegistrarOnboarding("INVITACION_PUBLICA_ENVIO_FALLIDO", "InvitacionCliente", nueva.Id);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            catch (Exception fallo)
            {
                logger.LogError("No se pudo confirmar la invalidacion de una invitacion. Tipo: {Tipo}", fallo.GetType().Name);
                return ServiceResult.Error("No se confirmo el envio ni la invalidacion. Reemita la invitacion antes de continuar.");
            }
            finally { DesvincularNuevas(anteriores); }
            return ServiceResult.Error("No se pudo confirmar el envio. La invitacion fue invalidada; puede reenviarla.");
        }
    }

    public async Task<bool> ValidarAsync(string? token)
    {
        if (!TokenInvitacion.FormatoValido(token)) return false;
        var hash = TokenInvitacion.Hash(token!);
        var i = await db.InvitacionesCliente.AsNoTracking().SingleOrDefaultAsync(i => i.TokenHash == hash);
        if (i == null) return false;
        var p = await db.Personas.AsNoTracking().SingleOrDefaultAsync(p => p.Id == i.PersonaId);
        return await ElegibleAsync(p) && Vigente(i, p!, Ahora);
    }

    public async Task<ActivarClienteViewModel?> PrepararActivacionAsync(string token)
    {
        if (!await ValidarAsync(token)) return null;
        var hash = TokenInvitacion.Hash(token);
        return await db.InvitacionesCliente.AsNoTracking().Where(i => i.TokenHash == hash)
            .Select(i => new ActivarClienteViewModel { Token = token, Nombre = i.Persona.Nombre ?? "",
                Apellido = i.Persona.Apellido ?? "", Dni = i.Persona.Dni ?? "", Telefono = i.Persona.Telefono ?? "", Email = i.EmailDestino }).SingleOrDefaultAsync();
    }

    public async Task<ServiceResult> ActivarAsync(ActivarClienteViewModel vm)
    {
        if (!RegistroCompletoCliente.DatosValidos(vm)) return ServiceResult.Error("Complete nombre, apellido, DNI y telefono validos.");
        if (!TokenInvitacion.FormatoValido(vm.Token)) return ServiceResult.Error(InvitacionNoDisponible);
        var username = IdentificadorCuenta.Normalizar(vm.Username);
        if (!IdentificadorCuenta.UsernameValido(username)) return ServiceResult.Error("Usuario obligatorio, hasta 50 caracteres y sin @.");
        if (!PasswordValidator.EsValida(vm.Password, out var error)) return ServiceResult.Error(error);
        if (vm.Password != vm.ConfirmarPassword) return ServiceResult.Error("Las contrasenas no coinciden.");
        if (!ContextoDisponible()) return ServiceResult.Error("Hay otra operacion pendiente.");
        var hash = TokenInvitacion.Hash(vm.Token);
        // Solo localiza el mutex. Todas las decisiones se repiten dentro de la transaccion.
        var personaId = await db.InvitacionesCliente.AsNoTracking().Where(i => i.TokenHash == hash)
            .Select(i => (int?)i.PersonaId).SingleOrDefaultAsync();
        if (!personaId.HasValue) return ServiceResult.Error(InvitacionNoDisponible);
        var anteriores = db.ChangeTracker.Entries().Select(e => e.Entity).ToHashSet(ReferenceEqualityComparer.Instance);
        Persona? modificada = null;
        Microsoft.EntityFrameworkCore.ChangeTracking.PropertyValues? valores = null;
        var confirmado = false;
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var p = await BloquearPersonaAsync(personaId.Value);
            if (!await ElegibleAsync(p)) return ServiceResult.Error(InvitacionNoDisponible);
            var i = await db.InvitacionesCliente.AsNoTracking().SingleOrDefaultAsync(i => i.TokenHash == hash);
            if (i == null || !Vigente(i, p!, Ahora)) return ServiceResult.Error(InvitacionNoDisponible);
            // Un autorregistro vencido no se activa aunque la limpieza todavía no haya corrido.
            var auto = await db.AutorregistrosCliente.AsNoTracking()
                .SingleOrDefaultAsync(a => a.PersonaId == personaId.Value && a.FechaCierre == null);
            if (auto != null && Ahora >= auto.FechaVencimiento) return ServiceResult.Error(InvitacionNoDisponible);
            if (await db.Usuarios.AnyAsync(u => u.Username == username))
                return ServiceResult.Error("El nombre de usuario no esta disponible.");
            if (await db.Usuarios.AnyAsync(u => u.EmailLogin == i.EmailDestino))
                return ServiceResult.Error("No se puede activar la cuenta. Contacte al taller.");
            if (await DniPersona.ExisteAsync(db, vm.Dni, p!.Id)) return ServiceResult.Error(DniPersona.Error);
            // La lectura bloqueada usa AsNoTracking. Recargar con seguimiento conserva
            // también el DVH sombra original antes de guardar Persona + cuenta + consumo.
            p = db.Personas.Local.SingleOrDefault(x => x.Id == personaId.Value) ?? p;
            db.Personas.Attach(p);
            await db.Entry(p).ReloadAsync();
            modificada = p; valores = db.Entry(p).CurrentValues.Clone();
            RegistroCompletoCliente.Aplicar(p, vm);
            var usuario = new Usuario { PersonaId = p!.Id, Username = username, EmailLogin = i.EmailDestino,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(vm.Password), Activo = true, PrimerLogin = false,
                SecurityStamp = Guid.NewGuid().ToString("N") };
            db.Usuarios.Add(usuario);
            await db.SaveChangesAsync();
            var ahora = Ahora;
            await db.InvitacionesCliente.Where(x => x.Id == i.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.FechaConsumida, ahora));
            await InvalidarAsync(p.Id, ahora);
            if (auto != null)
            {
                // Sólo la activación exitosa cierra el autorregistro; los intentos fallidos no tocan nada.
                await db.AutorregistrosCliente.Where(a => a.Id == auto.Id && a.FechaCierre == null).ExecuteUpdateAsync(s => s
                    .SetProperty(a => a.FechaCierre, ahora).SetProperty(a => a.MotivoCierre, AutorregistroCliente.MotivoActivado));
                auditoria.RegistrarAutorregistro("AUTORREGISTRO_ACTIVADO", p.Id);
            }
            auditoria.RegistrarActivacionCliente(usuario.Id);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            confirmado = true;
            return ServiceResult.Ok("Cuenta activada. Ya puede iniciar sesion con su usuario y contrasena.");
        }
        catch (Exception ex) when (EsVictimaDeadlock(ex))
        {
            // El await using ya dispuso la transaccion abortada; no continuar ni reintentar.
            logger.LogWarning("Activacion interrumpida por conflicto transitorio SQL 1205.");
            return ServiceResult.Error("No se pudo completar la activacion en este momento. Intente nuevamente.");
        }
        catch (Exception ex) when (ex is DbUpdateException or SqlException)
        {
            logger.LogWarning("No se pudo completar una activacion. Tipo: {Tipo}", ex.GetType().Name);
            return ServiceResult.Error("No se pudo activar la cuenta. Verifique la invitacion y la disponibilidad del usuario.");
        }
        finally {
            if (!confirmado && modificada != null && valores != null) {
                db.Entry(modificada).CurrentValues.SetValues(valores);
                db.Entry(modificada).OriginalValues.SetValues(valores);
                db.Entry(modificada).State = EntityState.Unchanged;
            }
            DesvincularNuevas(anteriores);
        }
    }

    internal static string FormatoFecha(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy 'a las' HH:mm", new System.Globalization.CultureInfo("es-AR")) + " h";

    // Recordatorio único del autorregistro. Reserva (en la misma transacción que el nuevo enlace, sin revocar el anterior), envío fuera de la
    // transacción y confirmación posterior (que revoca los enlaces previos). Ante un fallo explícito de SMTP se libera la reserva y se reintenta en el
    // próximo ciclo; ante una interrupción ambigua (después de reservar) NO se reenvía: prioriza no duplicar.
    internal async Task<ServiceResult> EnviarRecordatorioAsync(int autorregistroId)
    {
        if (!ContextoDisponible()) return ServiceResult.Error("Hay otra operacion pendiente.");
        Uri baseUri;
        try { baseUri = UrlBase(); }
        catch (InvalidOperationException) { return ServiceResult.Error("Falta Invitaciones:UrlBase."); }
        var personaId = await db.AutorregistrosCliente.AsNoTracking().Where(a => a.Id == autorregistroId)
            .Select(a => (int?)a.PersonaId).SingleOrDefaultAsync();
        if (!personaId.HasValue) return ServiceResult.Ok("Sin recordatorio pendiente.");
        string token; InvitacionCliente nueva; string email; string? nombre; DateTime vencimiento;
        var anteriores = db.ChangeTracker.Entries().Select(e => e.Entity).ToHashSet(ReferenceEqualityComparer.Instance);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var p = await BloquearPersonaAsync(personaId.Value);
            if (!await ElegibleAsync(p)) return ServiceResult.Ok("Sin recordatorio pendiente.");
            var a = await db.AutorregistrosCliente.AsNoTracking().SingleOrDefaultAsync(x => x.Id == autorregistroId);
            var ahora = Ahora;
            if (a == null || a.FechaCierre != null || ahora >= a.FechaVencimiento || a.FechaReservaRecordatorio != null ||
                a.FechaRecordatorioEnviado != null || ahora < a.FechaSolicitud + autorregistro.Recordatorio)
                return ServiceResult.Ok("Sin recordatorio pendiente.");
            email = IdentificadorCuenta.Normalizar(p!.Email);
            if (!string.Equals(email, a.EmailNormalizado, StringComparison.OrdinalIgnoreCase) ||
                await db.Usuarios.AnyAsync(u => u.EmailLogin == email))
                return ServiceResult.Ok("Sin recordatorio pendiente.");
            var reservadas = await db.AutorregistrosCliente.Where(x => x.Id == a.Id && x.FechaReservaRecordatorio == null && x.FechaCierre == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.FechaReservaRecordatorio, ahora));
            if (reservadas != 1) return ServiceResult.Ok("Sin recordatorio pendiente.");
            token = TokenInvitacion.Generar();
            // El enlace anterior se conserva (con su vencimiento original) hasta confirmar el envío del nuevo.
            vencimiento = a.FechaVencimiento; nombre = p.Nombre;
            nueva = new InvitacionCliente { PersonaId = personaId.Value, EmailDestino = email, TokenHash = TokenInvitacion.Hash(token),
                FechaCreacion = ahora, FechaExpiracion = AutorregistroOpciones.ExpiracionToken(ahora, a.FechaVencimiento) };
            db.InvitacionesCliente.Add(nueva);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (Exception ex) when (ex is DbUpdateException or SqlException)
        {
            logger.LogWarning("No se pudo reservar un recordatorio de autorregistro. Tipo: {Tipo}", ex.GetType().Name);
            return ServiceResult.Error("No se pudo reservar el recordatorio.");
        }
        finally { DesvincularNuevas(anteriores); }

        try
        {
            var enlace = new Uri(baseUri, "ActivacionCliente/Index").AbsoluteUri + "#" + token;
            await correo.EnviarPlantillaAsync(email, "Tu registro en MecaniCar360 sigue pendiente", PlantillaCorreo.Construir(
                "Tu registro todavía no está completo", nombre,
                ["Hace un día iniciaste tu registro en MecaniCar360, pero todavía no lo completaste. Podés continuar desde este enlace seguro; es un enlace nuevo y reemplaza al anterior."],
                new PlantillaCorreo.Boton("Completar mi registro", enlace),
                vencimiento: "Tu registro vence definitivamente el " + FormatoFecha(vencimiento) + ". Pasada esa fecha deberás iniciar el registro nuevamente.",
                avisos: ["Si no solicitaste una cuenta, podés ignorar este mensaje: no se creará ninguna cuenta sin tu confirmación."]));
        }
        catch (Exception ex)
        {
            logger.LogWarning(new EventId(4105, "AUTORREGISTRO_RECORDATORIO_FALLIDO"),
                "No se confirmó el recordatorio de autorregistro {InvitacionId}. Tipo: {Tipo}.", nueva.Id, ex.GetType().Name);
            try
            {
                await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                await BloquearPersonaAsync(personaId.Value);
                await db.InvitacionesCliente.Where(i => i.Id == nueva.Id && i.FechaConsumida == null && i.FechaInvalidacion == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(i => i.FechaInvalidacion, Ahora));
                await db.AutorregistrosCliente.Where(x => x.Id == autorregistroId && x.FechaRecordatorioEnviado == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.FechaReservaRecordatorio, (DateTime?)null));
                auditoria.RegistrarAutorregistro("AUTORREGISTRO_RECORDATORIO_ENVIO_FALLIDO", personaId.Value);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            catch (Exception fallo)
            {
                logger.LogError("No se pudo liberar la reserva de un recordatorio. Tipo: {Tipo}", fallo.GetType().Name);
            }
            finally { DesvincularNuevas(anteriores); }
            return ServiceResult.Error("No se pudo confirmar el envío del recordatorio.");
        }
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            await BloquearPersonaAsync(personaId.Value);
            // Con el envío confirmado, el enlace nuevo reemplaza a los ANTERIORES aún vigentes (salvo una activación
            // concurrente, que ya los invalidó a todos). La confirmación puede llegar tarde: bajo el bloqueo de la persona se
            // comprueba que este enlace siga vigente y solo se invalidan los de Id menor, nunca los posteriores.
            var ahoraConfirmacion = Ahora;
            var sigueVigente = await db.InvitacionesCliente.AnyAsync(i => i.Id == nueva.Id && i.PersonaId == personaId.Value &&
                i.FechaConsumida == null && i.FechaInvalidacion == null && ahoraConfirmacion < i.FechaExpiracion);
            if (sigueVigente)
                await db.InvitacionesCliente.Where(i => i.PersonaId == personaId.Value && i.Id < nueva.Id &&
                        i.FechaConsumida == null && i.FechaInvalidacion == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(i => i.FechaInvalidacion, ahoraConfirmacion));
            await db.AutorregistrosCliente.Where(x => x.Id == autorregistroId && x.FechaRecordatorioEnviado == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.FechaRecordatorioEnviado, ahoraConfirmacion));
            auditoria.RegistrarAutorregistro("AUTORREGISTRO_RECORDATORIO_ENVIADO", personaId.Value);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (Exception ex)
        {
            // SMTP aceptó el mensaje: la reserva se conserva y no se reenvía.
            logger.LogWarning("No se pudo confirmar un recordatorio ya enviado. Tipo: {Tipo}", ex.GetType().Name);
        }
        finally { DesvincularNuevas(anteriores); }
        return ServiceResult.Ok("Recordatorio enviado.");
    }

    private static bool EsVictimaDeadlock(Exception excepcion)
    {
        for (Exception? actual = excepcion; actual != null; actual = actual.InnerException)
            if (actual is SqlException { Number: 1205 }) return true;
        return false;
    }

    internal void DesvincularNuevas(HashSet<object> anteriores)
    {
        foreach (var e in db.ChangeTracker.Entries().Where(e => !anteriores.Contains(e.Entity)).ToList())
            e.State = EntityState.Detached;
    }
}
