using MecaniCar360.Helpers;
using MecaniCar360.Models;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using Xunit;

namespace MecaniCar360.Concurrency;

// Ciclo de vida del autorregistro público: unicidad por correo, recordatorio a las 24 h, vencimiento y limpieza a las 48 h.
// Reloj controlable (RelojPrueba); base aislada del harness; sin SMTP real. Cada caso usa correos propios.
public sealed class AutorregistroSqlTests
{
    [AutorregistroSqlTheory, Trait("Category", "AutorregistroSql")]
    [InlineData("Consecutivos")]
    [InlineData("Equivalentes")]
    [InlineData("Concurrentes")]
    [InlineData("CuentaActiva")]
    [InlineData("Recordatorio")]
    [InlineData("RecordatorioFalla")]
    [InlineData("DosEnlacesVigentes")]
    [InlineData("ConfirmacionTardia")]
    [InlineData("ActivadoNoRecuerdaNiSeElimina")]
    [InlineData("DniDuplicadoNoImpideVencer")]
    [InlineData("VencimientoAunConEnlaceAbierto")]
    [InlineData("NuevoRegistroTrasLimpieza")]
    [InlineData("ConservaClientePersonal")]
    [InlineData("ConservaConRelaciones")]
    [InlineData("ActivacionVsLimpieza")]
    public async Task Autorregistro_CicloDeVida(string caso)
    {
        var env = new AutorregistroSqlEnvironment();
        try
        {
            var email = "auto" + Guid.NewGuid().ToString("N")[..14] + "@example.invalid";
            switch (caso)
            {
                case "Consecutivos": await Consecutivos(env, email); break;
                case "Equivalentes":
                    await Solicitar(env, email);
                    await Solicitar(env, "  " + email.ToUpperInvariant() + " ");
                    Assert.Equal((1, 1), await Contar(env, email));
                    break;
                case "Concurrentes":
                    await Task.WhenAll(Solicitar(env, email), Solicitar(env, email.ToUpperInvariant()), Solicitar(env, " " + email + " "));
                    Assert.Equal((1, 1), await Contar(env, email));
                    Assert.Equal(1, await InvitacionesVigentes(env, email));
                    break;
                case "CuentaActiva":
                {
                    var f = await Fx.CreateAsync(env);
                    string correo;
                    await using (var s = await env.OpenAsync()) correo = (await s.Db.Usuarios.AsNoTracking().SingleAsync(u => u.PersonaId == f.Client)).EmailLogin;
                    await Solicitar(env, correo);
                    await Solicitar(env, correo.ToUpperInvariant());
                    Assert.Equal((1, 0), await Contar(env, correo));
                    break;
                }
                case "Recordatorio": await Recordatorio(env, email); break;
                case "RecordatorioFalla": await RecordatorioFalla(env, email); break;
                case "DosEnlacesVigentes": await DosEnlacesVigentes(env, email); break;
                case "ConfirmacionTardia": await ConfirmacionTardia(env, email); break;
                case "ActivadoNoRecuerdaNiSeElimina": await ActivadoNoRecuerda(env, email); break;
                case "DniDuplicadoNoImpideVencer": await DniDuplicado(env, email); break;
                case "VencimientoAunConEnlaceAbierto": await VencimientoConEnlace(env, email); break;
                case "NuevoRegistroTrasLimpieza": await NuevoTrasLimpieza(env, email); break;
                case "ConservaClientePersonal": await ConservaPersonal(env, email); break;
                case "ConservaConRelaciones": await ConservaRelaciones(env, email); break;
                case "ActivacionVsLimpieza": await ActivacionVsLimpieza(env); break;
                default: throw new InvalidOperationException(caso);
            }
        }
        finally { await env.VerifyAsync(); }
    }


    // Datos mínimos de apoyo (sin depender del harness de concurrencia): un ADMIN y un cliente con cuenta y un vehículo.
    private sealed class Fx
    {
        public int Admin { get; private set; }
        public int Client { get; private set; }
        public int[] Vehicles { get; private set; } = [];
        public static async Task<Fx> CreateAsync(AutorregistroSqlEnvironment env)
        {
            var f = new Fx(); var label = "TEST_AUTOREG_" + Guid.NewGuid().ToString("N");
            await using var scope = await env.OpenAsync();
            var db = scope.Db;
            var roles = await db.Roles.ToDictionaryAsync(r => r.Nombre);
            async Task<Usuario> User(string rol, int n)
            {
                var email = label + n + "@example.invalid";
                var persona = new Persona { Nombre = "Fixture", Apellido = label, Dni = "9" + RandomNumberGenerator.GetInt32(10000000, 99999999),
                    Telefono = "1123456789", Email = email, Activo = true };
                var usuario = new Usuario { Persona = persona, Username = "fixture" + Guid.NewGuid().ToString("N"), EmailLogin = email,
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("Fixture!9a" + Guid.NewGuid().ToString("N")), PrimerLogin = false, Activo = true };
                persona.Roles.Add(new PersonaRol { Persona = persona, Rol = roles[rol] });
                db.Usuarios.Add(usuario);
                await db.SaveChangesAsync();
                return usuario;
            }
            f.Admin = (await User("ADMIN", 0)).Id;
            f.Client = (await User("CLIENTE", 3)).PersonaId;
            var marca = new Marca { Nombre = label };
            var modelo = new Modelo { Nombre = label, Marca = marca };
            var v = new Vehiculo { Marca = marca, Modelo = modelo, Anio = 2024, Kilometraje = 100,
                Patente = "ZZ" + RandomNumberGenerator.GetInt32(100, 1000) + (char)('A' + RandomNumberGenerator.GetInt32(26)) + (char)('A' + RandomNumberGenerator.GetInt32(26)) };
            db.DominiosVehiculares.Add(new DominioVehicular { PersonaId = f.Client, Vehiculo = v, FechaDesde = DateTime.Now.AddDays(-1) });
            await db.SaveChangesAsync();
            f.Vehicles = [v.Id];
            return f;
        }
    }

    private static async Task Solicitar(AutorregistroSqlEnvironment env, string email, string nombre = "Ana")
    {
        await using var s = await env.OpenAsync();
        var r = await s.Registro.SolicitarAsync(new RegistroClienteViewModel { Nombre = nombre, Apellido = "Prueba", Email = email });
        Assert.True(r.Exitoso);
        Assert.Equal(RegistroClienteService.Respuesta, r.Mensaje); // respuesta pública neutra, sea cual sea el estado
    }

    private static async Task<(int Personas, int Autorregistros)> Contar(AutorregistroSqlEnvironment env, string email)
    {
        var clave = email.Trim().ToUpperInvariant();
        await using var s = await env.OpenAsync();
        return (await s.Db.Personas.CountAsync(p => p.Email != null && p.Email.Trim().ToUpper() == clave),
            await s.Db.AutorregistrosCliente.CountAsync(a => a.EmailNormalizado == clave));
    }

    private static async Task<AutorregistroCliente> Auto(AutorregistroSqlEnvironment env, string email)
    {
        var clave = email.Trim().ToUpperInvariant();
        await using var s = await env.OpenAsync();
        return await s.Db.AutorregistrosCliente.AsNoTracking().OrderByDescending(a => a.Id).FirstAsync(a => a.EmailNormalizado == clave);
    }

    private static async Task<int> InvitacionesVigentes(AutorregistroSqlEnvironment env, string email)
    {
        var clave = email.Trim().ToUpperInvariant();
        await using var s = await env.OpenAsync();
        return await s.Db.InvitacionesCliente.CountAsync(i => i.EmailDestino.ToUpper() == clave && i.FechaConsumida == null && i.FechaInvalidacion == null);
    }

    private static async Task<bool> PersonaExiste(AutorregistroSqlEnvironment env, int id)
    {
        await using var s = await env.OpenAsync();
        return await s.Db.Personas.AnyAsync(p => p.Id == id);
    }

    private static async Task<int> Auditorias(AutorregistroSqlEnvironment env, int personaId, string accion)
    {
        await using var s = await env.OpenAsync();
        return await s.Db.Auditorias.CountAsync(a => a.Entidad == "Persona" && a.EntidadId == personaId && a.Accion == accion);
    }

    private static async Task<bool> TokenValido(AutorregistroSqlEnvironment env, string token)
    {
        await using var s = await env.OpenAsync();
        return await s.Invitaciones.ValidarAsync(token);
    }

    private static async Task<ResumenAutorregistros> Mantener(AutorregistroSqlEnvironment env)
    {
        await using var s = await env.OpenAsync();
        return await s.Mantenimiento.EjecutarAsync();
    }

    private static ActivarClienteViewModel DatosActivacion(string token, string dni, string clave = "Fixture!9a") => new()
    {
        Token = token, Nombre = "Ana", Apellido = "Prueba", Dni = dni, Telefono = "1123456789",
        Username = "u" + Guid.NewGuid().ToString("N")[..16], Password = clave + Guid.NewGuid().ToString("N"), ConfirmarPassword = ""
    };

    private static async Task<MecaniCar360.Models.DTOs.ServiceResult> Activar(AutorregistroSqlEnvironment env, string token, string dni)
    {
        var vm = DatosActivacion(token, dni); vm.ConfirmarPassword = vm.Password;
        await using var s = await env.OpenAsync();
        return await s.Invitaciones.ActivarAsync(vm);
    }

    private static string DniUnico() => "8" + Random.Shared.Next(10000000, 99999999);

    private static async Task Consecutivos(AutorregistroSqlEnvironment env, string email)
    {
        await Solicitar(env, email);
        await Solicitar(env, email, "Otro nombre"); // dentro del intervalo mínimo: no reenvía ni crea nada
        Assert.Equal((1, 1), await Contar(env, email));
        Assert.Equal(1, env.Correo.Intentos);
        var inicial = await Auto(env, email);
        var primerToken = env.Correo.UltimoToken;
        await using (var s = await env.OpenAsync())
            Assert.Equal("Ana", (await s.Db.Personas.AsNoTracking().SingleAsync(p => p.Id == inicial.PersonaId)).Nombre); // datos intactos
        Assert.Equal(inicial.FechaSolicitud + TimeSpan.FromHours(48), inicial.FechaVencimiento);

        env.Reloj.Avanzar(TimeSpan.FromMinutes(6)); // superado el intervalo mínimo de reenvío
        await Solicitar(env, email);
        Assert.Equal(2, env.Correo.Intentos);
        Assert.NotEqual(primerToken, env.Correo.UltimoToken);
        Assert.False(await TokenValido(env, primerToken));        // un solo enlace válido a la vez
        Assert.True(await TokenValido(env, env.Correo.UltimoToken));
        Assert.Equal(1, await InvitacionesVigentes(env, email));
        var luego = await Auto(env, email);
        Assert.Equal(inicial.FechaVencimiento, luego.FechaVencimiento);   // el reenvío no reinicia el plazo definitivo
        Assert.Equal((1, 1), await Contar(env, email));
        await using var r = await env.OpenAsync();
        Assert.True((await r.Db.InvitacionesCliente.AsNoTracking().Where(i => i.PersonaId == inicial.PersonaId).MaxAsync(i => i.FechaExpiracion)) <= inicial.FechaVencimiento);
    }

    private static async Task Recordatorio(AutorregistroSqlEnvironment env, string email)
    {
        await Solicitar(env, email);
        var a = await Auto(env, email);
        var viejo = env.Correo.UltimoToken;
        env.Reloj.Avanzar(TimeSpan.FromHours(23) + TimeSpan.FromMinutes(59));
        Assert.Equal(0, (await Mantener(env)).Recordatorios);
        Assert.Equal(1, env.Correo.Intentos);
        env.Reloj.Avanzar(TimeSpan.FromMinutes(2));
        Assert.Equal(1, (await Mantener(env)).Recordatorios);
        Assert.Equal(2, env.Correo.Intentos);
        Assert.Equal(0, (await Mantener(env)).Recordatorios);                  // nunca un segundo recordatorio
        Assert.Equal(2, env.Correo.Intentos);
        Assert.Equal(1, await Auditorias(env, a.PersonaId, "AUTORREGISTRO_RECORDATORIO_ENVIADO"));
        var cuerpo = env.Correo.UltimoCuerpo;
        Assert.Contains("Hola, Ana:", cuerpo);
        Assert.Contains(a.FechaVencimiento.ToLocalTime().ToString("dd/MM/yyyy"), cuerpo);
        Assert.DoesNotContain("DNI", cuerpo, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, env.Correo.UltimasVistasTexto);
        Assert.False(await TokenValido(env, viejo));
        Assert.True(await TokenValido(env, env.Correo.UltimoToken));
        var despues = await Auto(env, email);
        Assert.Equal(a.FechaVencimiento, despues.FechaVencimiento);
        Assert.NotNull(despues.FechaRecordatorioEnviado);
        await using var s = await env.OpenAsync();
        Assert.Equal(a.FechaVencimiento, await s.Db.InvitacionesCliente.AsNoTracking().Where(i => i.PersonaId == a.PersonaId && i.FechaInvalidacion == null).MaxAsync(i => i.FechaExpiracion));
    }

    // Caso excepcional: un envío exitoso cuya confirmación falla deja vigentes el enlace anterior y el nuevo.
    private static async Task DosEnlacesVigentes(AutorregistroSqlEnvironment env, string email)
    {
        await Solicitar(env, email);
        var a = await Auto(env, email);
        var primero = env.Correo.UltimoToken;
        env.Reloj.Avanzar(TimeSpan.FromHours(25));
        var segundo = MecaniCar360.Helpers.TokenInvitacion.Generar();
        var tercero = MecaniCar360.Helpers.TokenInvitacion.Generar();
        var ahora = env.Reloj.GetUtcNow().UtcDateTime;
        await using (var s = await env.OpenAsync())
        {
            foreach (var t in new[] { segundo, tercero })
                s.Db.InvitacionesCliente.Add(new InvitacionCliente { PersonaId = a.PersonaId, EmailDestino = a.EmailNormalizado,
                    TokenHash = MecaniCar360.Helpers.TokenInvitacion.Hash(t), FechaCreacion = ahora,
                    FechaExpiracion = MecaniCar360.Helpers.AutorregistroOpciones.ExpiracionToken(ahora, a.FechaVencimiento) });
            await s.Db.SaveChangesAsync();
        }
        Assert.True(await TokenValido(env, primero));
        Assert.True(await TokenValido(env, segundo));
        await using (var r = await env.OpenAsync())
            Assert.All(await r.Db.InvitacionesCliente.AsNoTracking().Where(i => i.PersonaId == a.PersonaId).ToListAsync(),
                i => Assert.True(i.FechaExpiracion <= a.FechaVencimiento && i.FechaExpiracion <= i.FechaCreacion.AddHours(48)));   // ninguno supera el vencimiento original
        // Activaciones concurrentes con enlaces distintos: exactamente una prospera.
        var resultados = await Task.WhenAll(Activar(env, segundo, DniUnico()), Activar(env, tercero, DniUnico()));
        Assert.Equal(1, resultados.Count(x => x.Exitoso));
        Assert.False(await TokenValido(env, primero));       // el uso de uno invalida los restantes
        Assert.False(await TokenValido(env, segundo));
        Assert.False(await TokenValido(env, tercero));
        Assert.False((await Activar(env, primero, DniUnico())).Exitoso);   // sin segunda activación ni reutilización
        Assert.False((await Activar(env, segundo, DniUnico())).Exitoso);
        Assert.False((await Activar(env, tercero, DniUnico())).Exitoso);
        await using var u = await env.OpenAsync();
        Assert.Equal(1, await u.Db.Usuarios.CountAsync(x => x.PersonaId == a.PersonaId));
        Assert.Equal(0, await u.Db.InvitacionesCliente.CountAsync(i => i.PersonaId == a.PersonaId && i.FechaConsumida == null && i.FechaInvalidacion == null));
    }

    // Regresión (PR #7, 2.ª revisión): la confirmación demorada del recordatorio A no puede invalidar la invitación B,
    // emitida por el flujo real mientras A estaba en el envío (SMTP simulado, sin esperas reales).
    private static async Task ConfirmacionTardia(AutorregistroSqlEnvironment env, string email)
    {
        await Solicitar(env, email);
        var inicial = await Auto(env, email);
        var original = env.Correo.UltimoToken;
        env.Reloj.Avanzar(TimeSpan.FromHours(24) + TimeSpan.FromMinutes(1));
        string tokenA = "";
        env.Correo.DuranteElEnvio = async () =>
        {
            tokenA = env.Correo.UltimoToken;
            env.Reloj.Avanzar(TimeSpan.FromMinutes(6));   // permite la reemisión (intervalo mínimo superado)
            await Solicitar(env, email);                   // B: reemisión mediante el servicio real, antes de confirmar A
        };
        Assert.Equal(1, (await Mantener(env)).Recordatorios);   // la confirmación de A se completa después de emitir B
        var tokenB = env.Correo.UltimoToken;
        Assert.NotEqual(tokenA, tokenB);
        Assert.False(await TokenValido(env, original));
        Assert.False(await TokenValido(env, tokenA));            // A permanece invalidada
        Assert.True(await TokenValido(env, tokenB));             // B no fue invalidada por la confirmación tardía
        Assert.Equal(1, await InvitacionesVigentes(env, email));
        var luego = await Auto(env, email);
        Assert.Equal(inicial.FechaVencimiento, luego.FechaVencimiento);
        Assert.NotNull(luego.FechaRecordatorioEnviado);
        await using (var s = await env.OpenAsync())
            Assert.All(await s.Db.InvitacionesCliente.AsNoTracking().Where(i => i.PersonaId == inicial.PersonaId).ToListAsync(),
                i => Assert.True(i.FechaExpiracion <= inicial.FechaVencimiento));
        Assert.False((await Activar(env, tokenA, DniUnico())).Exitoso);   // A no puede reutilizarse
        Assert.True((await Activar(env, tokenB, DniUnico())).Exitoso);    // B permite activar la cuenta
        Assert.False((await Activar(env, tokenB, DniUnico())).Exitoso);
        await using var u = await env.OpenAsync();
        Assert.Equal(1, await u.Db.Usuarios.CountAsync(x => x.PersonaId == inicial.PersonaId));
        Assert.Equal(0, await u.Db.InvitacionesCliente.CountAsync(i => i.PersonaId == inicial.PersonaId && i.FechaConsumida == null && i.FechaInvalidacion == null));
    }

    private static async Task RecordatorioFalla(AutorregistroSqlEnvironment env, string email)
    {
        await Solicitar(env, email);
        var original = env.Correo.UltimoToken;
        env.Reloj.Avanzar(TimeSpan.FromHours(24) + TimeSpan.FromMinutes(1));
        env.Correo.Fallar = true;
        Assert.Equal(0, (await Mantener(env)).Recordatorios);
        var a = await Auto(env, email);
        Assert.Null(a.FechaReservaRecordatorio);                                // reserva liberada tras un fallo explícito
        Assert.Null(a.FechaRecordatorioEnviado);
        Assert.Equal(1, await Auditorias(env, a.PersonaId, "AUTORREGISTRO_RECORDATORIO_ENVIO_FALLIDO"));
        Assert.True(await TokenValido(env, original));                          // el enlace recibido sigue vigente tras el fallo
        Assert.Equal(1, await InvitacionesVigentes(env, email));
        env.Correo.Fallar = false;
        Assert.Equal(1, (await Mantener(env)).Recordatorios);                   // el siguiente ciclo lo reintenta
        Assert.Equal(0, (await Mantener(env)).Recordatorios);
        Assert.Equal(3, env.Correo.Intentos);                                   // alta + intento fallido + recordatorio
        Assert.False(await TokenValido(env, original));                         // confirmado el envío, el nuevo reemplaza al anterior
        Assert.True(await TokenValido(env, env.Correo.UltimoToken));
        Assert.Equal(1, await InvitacionesVigentes(env, email));
        Assert.Equal(a.FechaVencimiento, (await Auto(env, email)).FechaVencimiento);   // no se extiende el vencimiento
        Assert.NotNull((await Auto(env, email)).FechaRecordatorioEnviado);
    }

    private static async Task ActivadoNoRecuerda(AutorregistroSqlEnvironment env, string email)
    {
        await Solicitar(env, email);
        var a = await Auto(env, email);
        env.Reloj.Avanzar(TimeSpan.FromHours(1));
        Assert.True((await Activar(env, env.Correo.UltimoToken, DniUnico())).Exitoso);
        var cerrada = await Auto(env, email);
        Assert.NotNull(cerrada.FechaCierre);
        Assert.Equal(AutorregistroCliente.MotivoActivado, cerrada.MotivoCierre);
        Assert.Equal(1, await Auditorias(env, a.PersonaId, "AUTORREGISTRO_ACTIVADO"));
        env.Reloj.Avanzar(TimeSpan.FromHours(25));
        var r1 = await Mantener(env);
        env.Reloj.Avanzar(TimeSpan.FromHours(30));
        var r2 = await Mantener(env);
        Assert.Equal(0, await Auditorias(env, a.PersonaId, "AUTORREGISTRO_RECORDATORIO_ENVIADO")); // sin recordatorios (la base se comparte entre casos)
        Assert.True(await PersonaExiste(env, a.PersonaId));
        await using var s = await env.OpenAsync();
        Assert.True(await s.Db.Usuarios.AnyAsync(u => u.PersonaId == a.PersonaId));
    }

    private static async Task DniDuplicado(AutorregistroSqlEnvironment env, string email)
    {
        var f = await Fx.CreateAsync(env);
        string dniExistente;
        await using (var s = await env.OpenAsync()) dniExistente = (await s.Db.Personas.AsNoTracking().SingleAsync(p => p.Id == f.Client)).Dni!;
        await Solicitar(env, email);
        var a = await Auto(env, email);
        var token = env.Correo.UltimoToken;
        env.Reloj.Avanzar(TimeSpan.FromHours(30));
        var r = await Activar(env, token, dniExistente);
        Assert.False(r.Exitoso);
        Assert.Equal(DniPersona.Error, r.Mensaje);
        Assert.Null((await Auto(env, email)).FechaCierre);                       // el intento fallido no cierra ni prolonga nada
        Assert.Equal(a.FechaVencimiento, (await Auto(env, email)).FechaVencimiento);
        env.Reloj.Avanzar(TimeSpan.FromHours(18) + TimeSpan.FromMinutes(1));
        Assert.True((await Mantener(env)).Eliminados >= 1);
        Assert.False(await PersonaExiste(env, a.PersonaId));
    }

    private static async Task VencimientoConEnlace(AutorregistroSqlEnvironment env, string email)
    {
        await Solicitar(env, email);
        var a = await Auto(env, email);
        var token = env.Correo.UltimoToken;
        env.Reloj.Avanzar(TimeSpan.FromHours(10));
        await using (var s = await env.OpenAsync()) Assert.NotNull(await s.Invitaciones.PrepararActivacionAsync(token)); // abrió el enlace
        var malo = DatosActivacion(token, DniUnico(), "x"); malo.ConfirmarPassword = "otra";
        await using (var s = await env.OpenAsync()) Assert.False((await s.Invitaciones.ActivarAsync(malo)).Exitoso);     // datos inválidos
        env.Reloj.Ahora = new DateTimeOffset(a.FechaVencimiento, TimeSpan.Zero) + TimeSpan.FromSeconds(1);
        Assert.False((await Activar(env, token, DniUnico())).Exitoso);          // vencido: no activa aunque la limpieza no haya corrido
        Assert.False(await TokenValido(env, token));
        Assert.True(await PersonaExiste(env, a.PersonaId));
        var resumen = await Mantener(env);                                      // la base se comparte entre casos: se verifica por Persona
        Assert.True(resumen.Eliminados >= 1);
        Assert.False(await PersonaExiste(env, a.PersonaId));
        Assert.Equal((0, 0), await Contar(env, email));
        Assert.Equal(1, await Auditorias(env, a.PersonaId, "AUTORREGISTRO_VENCIDO"));
        Assert.Equal(1, await Auditorias(env, a.PersonaId, "AUTORREGISTRO_ELIMINADO"));   // la traza subsiste a la eliminación
    }

    private static async Task NuevoTrasLimpieza(AutorregistroSqlEnvironment env, string email)
    {
        await Solicitar(env, email);
        var a = await Auto(env, email);
        env.Reloj.Ahora = new DateTimeOffset(a.FechaVencimiento, TimeSpan.Zero) + TimeSpan.FromSeconds(1);
        await Solicitar(env, email);                                            // vencido sin limpiar: neutral, sin nueva Persona
        Assert.Equal((1, 1), await Contar(env, email));
        Assert.Equal(1, env.Correo.Intentos);
        Assert.True((await Mantener(env)).Eliminados >= 1);
        await Solicitar(env, email);                                            // ahora sí se admite un registro nuevo
        Assert.Equal((1, 1), await Contar(env, email));
        var b = await Auto(env, email);
        Assert.NotEqual(a.PersonaId, b.PersonaId);
        Assert.Equal(b.FechaSolicitud + TimeSpan.FromHours(48), b.FechaVencimiento);
        Assert.True(b.FechaVencimiento > a.FechaVencimiento);
        Assert.Equal(2, env.Correo.Intentos);
    }

    private static async Task<int> CrearClientePersonal(AutorregistroSqlEnvironment env, Fx f, string email)
    {
        await using var s = await env.OpenAsync();
        var rol = await s.Db.Roles.SingleAsync(r => r.Nombre == "CLIENTE");
        var p = new Persona { Nombre = "Cliente", Apellido = "Taller", Dni = DniUnico(), Telefono = "1123456789", Email = email, Activo = true };
        p.Roles.Add(new PersonaRol { Persona = p, Rol = rol, OtorgadoPorUsuarioId = f.Admin });
        s.Db.Personas.Add(p);
        await s.Db.SaveChangesAsync();
        return p.Id;
    }

    private static async Task ConservaPersonal(AutorregistroSqlEnvironment env, string email)
    {
        var f = await Fx.CreateAsync(env);
        var id = await CrearClientePersonal(env, f, email);
        await Solicitar(env, email);                                            // reutiliza la Persona del taller; no crea autorregistro
        Assert.Equal((1, 0), await Contar(env, email));
        env.Reloj.Avanzar(TimeSpan.FromHours(100));
        await Mantener(env);
        Assert.True(await PersonaExiste(env, id));
    }

    private static async Task ConservaRelaciones(AutorregistroSqlEnvironment env, string email)
    {
        var f = await Fx.CreateAsync(env);
        await Solicitar(env, email);
        var a = await Auto(env, email);
        await using (var s = await env.OpenAsync())
        {
            var modelo = await s.Db.Vehiculos.AsNoTracking().Where(v => v.Id == f.Vehicles[0]).Select(v => new { v.MarcaId, v.ModeloId }).SingleAsync();
            var v = new Vehiculo { MarcaId = modelo.MarcaId, ModeloId = modelo.ModeloId, Anio = 2024, Kilometraje = 1,
                Patente = "ZY" + Random.Shared.Next(100, 999) + "AB" };
            s.Db.DominiosVehiculares.Add(new DominioVehicular { PersonaId = a.PersonaId, Vehiculo = v, FechaDesde = DateTime.Now.AddDays(-1) });
            await s.Db.SaveChangesAsync();
        }
        env.Reloj.Avanzar(TimeSpan.FromHours(49));
        var r = await Mantener(env);
        Assert.Equal(1, r.Conservados);
        Assert.Equal(0, r.Eliminados);
        Assert.True(await PersonaExiste(env, a.PersonaId));
        Assert.Equal(AutorregistroCliente.MotivoVencidoConservado, (await Auto(env, email)).MotivoCierre);
        Assert.Equal(1, await Auditorias(env, a.PersonaId, "AUTORREGISTRO_VENCIDO_CONSERVADO"));
    }

    private static async Task ActivacionVsLimpieza(AutorregistroSqlEnvironment env)
    {
        for (var i = 0; i < 4; i++)
        {
            var email = "race" + Guid.NewGuid().ToString("N")[..14] + "@example.invalid";
            await Solicitar(env, email);
            var a = await Auto(env, email);
            var token = env.Correo.UltimoToken;
            var limite = new DateTimeOffset(a.FechaVencimiento, TimeSpan.Zero);
            env.RelojScope = new RelojPrueba(limite - TimeSpan.FromSeconds(2));
            await using var sa = await env.OpenAsync();
            env.RelojScope = new RelojPrueba(limite + TimeSpan.FromSeconds(1));
            await using var sb = await env.OpenAsync();
            env.RelojScope = null;
            var vm = DatosActivacion(token, DniUnico()); vm.ConfirmarPassword = vm.Password;
            var tareas = await Task.WhenAll(Task.Run(async () => (object)await sa.Invitaciones.ActivarAsync(vm)),
                Task.Run(async () => (object)await sb.Mantenimiento.EjecutarAsync()));
            await using var leer = await env.OpenAsync();
            var activada = await leer.Db.Usuarios.AnyAsync(u => u.PersonaId == a.PersonaId);
            var persona = await leer.Db.Personas.AnyAsync(p => p.Id == a.PersonaId);
            var auto = await leer.Db.AutorregistrosCliente.AsNoTracking().SingleOrDefaultAsync(x => x.Id == a.Id);
            // O gana la activación (cuenta y persona intactas, autorregistro cerrado como Activado) o gana la limpieza
            // (sin persona, sin usuario, sin autorregistro). Nunca un estado mixto ni una cuenta huérfana.
            if (activada) { Assert.True(persona); Assert.Equal(AutorregistroCliente.MotivoActivado, auto?.MotivoCierre); }
            else { Assert.False(persona); Assert.Null(auto); }
        }
    }
}
