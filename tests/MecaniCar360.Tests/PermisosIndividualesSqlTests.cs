using System.Data.Common;
using System.Security.Claims;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;

namespace MecaniCar360.Tests;

// Opt-in (MC360_SEG_CONNECTION, base aislada MecaniCar360_Concurrency_<GUID>). Todas las escrituras pasan por servicios o por EF
// (coordinador DVH/DVV); el SQL directo se usa sólo para LEER o para alterar a propósito un dato y restaurarlo.
[Collection(BaseSeguridadCompartida.Nombre)]
public sealed class PermisosIndividualesSqlTests(ITestOutputHelper output)
{
    private sealed class Contador : DbCommandInterceptor
    {
        public int Consultas;
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand c, CommandEventData e,
            InterceptionResult<DbDataReader> r, CancellationToken ct = default)
        { Interlocked.Increment(ref Consultas); return base.ReaderExecutingAsync(c, e, r, ct); }
    }

    private sealed class Entorno : IAsyncDisposable
    {
        public string Cs = "";
        public DbContextOptions<MecaniCarContext> Opciones = null!;
        public ServiceProvider Servicios = null!;
        public static Entorno Crear()
        {
            var cs = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("MC360_SEG_CONNECTION"));
            Assert.True(cs.DataSource == @"BOOK-JKTL5UI49E\CABRALPEDRO" && cs.InitialCatalog.StartsWith("MecaniCar360_Concurrency_")
                && cs.IntegratedSecurity, "Sólo una base aislada MecaniCar360_Concurrency_<GUID> está permitida.");
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["Smtp:Host"] = "127.0.0.1", ["Smtp:Port"] = "1", ["Smtp:User"] = "f@example.invalid", ["Smtp:Password"] = "f" }).Build();
            var e = new Entorno { Cs = cs.ConnectionString };
            e.Opciones = new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(cs.ConnectionString).Options;
            e.Servicios = new ServiceCollection().AddLogging().AddHttpContextAccessor()
                .AddDbContext<MecaniCarContext>(b => b.UseSqlServer(cs.ConnectionString))
                .AddSingleton<IConfiguration>(config)
                .AddScoped<PermisoService>().AddScoped<AuditoriaService>().AddScoped<PersonaService>()
                .AddScoped<NotificacionService>().AddScoped<StockService>().AddScoped<PermisosIndividualesService>()
                .BuildServiceProvider();
            return e;
        }
        public MecaniCarContext Ctx() => new(Opciones);
        public async Task<T> Usar<T>(int actor, Func<IServiceProvider, Task<T>> f)
        {
            using var scope = Servicios.CreateScope();
            var acc = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
            acc.HttpContext = new DefaultHttpContext
            { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, actor.ToString()) }, "fixture")) };
            try { return await f(scope.ServiceProvider); } finally { acc.HttpContext = null; }
        }
        public async Task<T?> Escalar<T>(string sql)
        {
            await using var c = new SqlConnection(Cs); await c.OpenAsync();
            await using var cmd = c.CreateCommand(); cmd.CommandText = sql;
            var v = await cmd.ExecuteScalarAsync();
            return v == null || v is DBNull ? default : (T)Convert.ChangeType(v, typeof(T));
        }
        public async Task Sql(string sql)
        {
            await using var c = new SqlConnection(Cs); await c.OpenAsync();
            await using var cmd = c.CreateCommand(); cmd.CommandText = sql; await cmd.ExecuteNonQueryAsync();
        }
        public async Task<List<string>> Errores()
        {
            await using var db = Ctx();
            var r = await new IntegridadService(db).VerificarAsync();
            return r.Errores.Select(x => $"{x.Entidad}:{x.Tipo}").ToList();
        }
        public async Task<(int UsuarioId, int PersonaId)> Crear(string[] roles, string prefijo)
        {
            await using var db = Ctx();
            var p = new Persona { Nombre = prefijo, Apellido = "Prueba", Dni = "8" + Random.Shared.NextInt64(10_000_000, 99_999_999),
                Telefono = "1100000000", Email = prefijo + "@example.invalid", Activo = true };
            foreach (var r in roles)
                p.Roles.Add(new PersonaRol { Rol = await db.Roles.SingleAsync(x => x.Nombre == r), FechaAlta = DateTime.Now });
            var u = new Usuario { Persona = p, Username = prefijo, EmailLogin = prefijo + "@example.invalid",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Fixture!9a" + Guid.NewGuid().ToString("N")),
                Activo = true, PrimerLogin = false, FechaCreacion = DateTime.Now, SecurityStamp = Guid.NewGuid().ToString("N") };
            db.Usuarios.Add(u); await db.SaveChangesAsync();
            return (u.Id, p.Id);
        }
        public Task<bool> Tiene(int usuario, string patente) => Usar(usuario, async sp => await sp.GetRequiredService<PermisoService>().TienePermisoAsync(usuario, patente));
        public async Task<string> Huella(int admin, int persona) =>
            (await Usar(admin, sp => sp.GetRequiredService<PermisosIndividualesService>().ObtenerAsync(admin, persona))).Data!.Huella;
        public async Task<MecaniCar360.Models.DTOs.ServiceResult> Aplicar(int admin, int persona, string motivo, params (string P, AccionPermiso A)[] c) =>
            await Usar(admin, async sp =>
            {
                var s = sp.GetRequiredService<PermisosIndividualesService>();
                var h = (await s.ObtenerAsync(admin, persona)).Data?.Huella ?? "";
                return await s.AplicarAsync(admin, persona, c.Select(x => new CambioPermiso(x.P, x.A)).ToList(), motivo, h);
            });
        public async Task<string> Stamp(int usuario) => (await Escalar<string>($"SELECT SecurityStamp FROM Usuarios WHERE Id={usuario}"))!;
        public async Task<int> Admin() => (await Crear(new[] { "ADMIN" }, "adm" + Guid.NewGuid().ToString("N")[..10])).UsuarioId;
        public ValueTask DisposeAsync() => Servicios.DisposeAsync();
    }

    private const string Motivo = "Ajuste operativo autorizado por la jefatura";

    [SegSqlFact]
    public async Task Detalle_CoincideConConsulta_AlHabilitarClienteYDesactivarCuenta()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.Admin();
        var cliente = await e.Crear(new[] { "CLIENTE" }, "cli" + s);
        var stock = await e.Crear(new[] { "STOCK" }, "stk" + s);

        async Task Comparar(int personaId, string patente, bool efectiva)
        {
            await using var db = e.Ctx();
            var detalle = await new PermisoService(db).ResolverDetalleAsync(personaId);
            var consulta = await new ConsultaPermisosService(db, new PermisoService(db)).ConsultarAsync(admin, personaId);
            Assert.NotNull(detalle);
            Assert.Contains(patente, detalle.Heredadas.Keys);
            Assert.Equal(efectiva, detalle.Efectivas.Contains(patente));
            Assert.True(detalle.Efectivas.SetEquals(consulta.Data!.Persona!.Patentes));
        }

        await Comparar(cliente.PersonaId, "CLIENTE_TURNO_VER", false);
        await Comparar(stock.PersonaId, "STOCK_VER", true);
        await using (var db = e.Ctx())
        {
            var usuario = await db.Usuarios.SingleAsync(u => u.Id == cliente.UsuarioId);
            var ahora = DateTime.UtcNow;
            db.InvitacionesCliente.Add(new InvitacionCliente
            {
                PersonaId = cliente.PersonaId, EmailDestino = usuario.EmailLogin,
                TokenHash = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)),
                FechaCreacion = ahora.AddMinutes(-1), FechaExpiracion = ahora.AddHours(1), FechaConsumida = ahora
            });
            (await db.Usuarios.SingleAsync(u => u.Id == stock.UsuarioId)).Activo = false;
            await db.SaveChangesAsync();
        }
        await Comparar(cliente.PersonaId, "CLIENTE_TURNO_VER", true);
        await Comparar(stock.PersonaId, "STOCK_VER", false);
        Assert.Empty(await e.Errores());
    }

    [SegSqlFact]
    public async Task Stock_A_SoloIngresos_B_SoloSalidas_ServidorYSesion()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.Admin();
        var a = await e.Crear(new[] { "STOCK" }, "stka" + s);
        var b = await e.Crear(new[] { "STOCK" }, "stkb" + s);
        Assert.True(await e.Tiene(a.UsuarioId, "STOCK_SALIDA_REGISTRAR"));
        var stampA = await e.Stamp(a.UsuarioId);
        var r1 = await e.Aplicar(admin, a.PersonaId, Motivo, ("STOCK_SALIDA_REGISTRAR", AccionPermiso.Denegar), ("STOCK_AJUSTE_REGISTRAR", AccionPermiso.Denegar));
        Assert.True(r1.Exitoso, r1.Mensaje);
        var r2 = await e.Aplicar(admin, b.PersonaId, Motivo, ("STOCK_INGRESO_REGISTRAR", AccionPermiso.Denegar));
        Assert.True(r2.Exitoso, r2.Mensaje);

        Assert.True(await e.Tiene(a.UsuarioId, "STOCK_INGRESO_REGISTRAR"));
        Assert.False(await e.Tiene(a.UsuarioId, "STOCK_SALIDA_REGISTRAR"));
        Assert.False(await e.Tiene(a.UsuarioId, "STOCK_AJUSTE_REGISTRAR"));
        Assert.True(await e.Tiene(b.UsuarioId, "STOCK_SALIDA_REGISTRAR"));
        Assert.False(await e.Tiene(b.UsuarioId, "STOCK_INGRESO_REGISTRAR"));
        Assert.True(await e.Tiene(b.UsuarioId, "STOCK_MOVIMIENTO_VER"));

        // POST forjado: el servicio de negocio decide por operación (denegado = "Acceso denegado."; autorizado = falla de validación posterior).
        var clave = Guid.NewGuid();
        async Task<string> Salida(int u) => (await e.Usar(u, sp => sp.GetRequiredService<StockService>().RegistrarSalidaAsync(0, 0, u, null, 0, clave))).Mensaje;
        async Task<string> Ingreso(int u) => (await e.Usar(u, sp => sp.GetRequiredService<StockService>().RegistrarIngresoAsync(0, 0, 0, 1m, u, null, clave))).Mensaje;
        Assert.Equal("Acceso denegado.", await Salida(a.UsuarioId));
        Assert.NotEqual("Acceso denegado.", await Salida(b.UsuarioId));
        Assert.Equal("Acceso denegado.", await Ingreso(b.UsuarioId));
        Assert.NotEqual("Acceso denegado.", await Ingreso(a.UsuarioId));

        // Reducción efectiva => el stamp rota; una concesión pura no lo rota.
        Assert.NotEqual(stampA, await e.Stamp(a.UsuarioId));
        var cajero = await e.Crear(new[] { "CAJA" }, "cj" + s);
        var stampC = await e.Stamp(cajero.UsuarioId);
        var rc = await e.Aplicar(admin, cajero.PersonaId, Motivo, ("STOCK_VER", AccionPermiso.Permitir));
        Assert.True(rc.Exitoso, rc.Mensaje);
        Assert.True(await e.Tiene(cajero.UsuarioId, "STOCK_VER"));
        Assert.Equal(stampC, await e.Stamp(cajero.UsuarioId));

        // Auditoría: un evento por patente con motivo y sin duplicados; los rotatorios se registran.
        Assert.Equal(2, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='PERMISO_INDIVIDUAL_DENEGADO' AND EntidadId={a.PersonaId} AND Descripcion LIKE '%{Motivo}%'"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='SESIONES_REVOCADAS_POR_PERMISOS' AND EntidadId={a.PersonaId}"));
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='SESIONES_REVOCADAS_POR_PERMISOS' AND EntidadId={cajero.PersonaId}"));
        Assert.Empty(await e.Errores());
    }

    [SegSqlFact]
    public async Task Caja_Mecanico_MismoRol_PermisosEfectivosDistintos()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.Admin();
        var c1 = await e.Crear(new[] { "CAJA" }, "c1" + s); var c2 = await e.Crear(new[] { "CAJA" }, "c2" + s);
        var m1 = await e.Crear(new[] { "MECANICO" }, "m1" + s); var m2 = await e.Crear(new[] { "MECANICO" }, "m2" + s);
        Assert.True((await e.Aplicar(admin, c1.PersonaId, Motivo, ("PAGO_REGISTRAR", AccionPermiso.Denegar))).Exitoso);
        Assert.True((await e.Aplicar(admin, c2.PersonaId, Motivo, ("FACTURA_CREAR", AccionPermiso.Denegar))).Exitoso);
        Assert.True((await e.Aplicar(admin, m1.PersonaId, Motivo, ("EVIDENCIA_CREAR", AccionPermiso.Denegar))).Exitoso);
        Assert.False(await e.Tiene(c1.UsuarioId, "PAGO_REGISTRAR")); Assert.True(await e.Tiene(c1.UsuarioId, "FACTURA_CREAR"));
        Assert.True(await e.Tiene(c2.UsuarioId, "PAGO_REGISTRAR")); Assert.False(await e.Tiene(c2.UsuarioId, "FACTURA_CREAR"));
        Assert.False(await e.Tiene(m1.UsuarioId, "EVIDENCIA_CREAR")); Assert.True(await e.Tiene(m2.UsuarioId, "EVIDENCIA_CREAR"));
        Assert.Empty(await e.Errores());
    }

    [SegSqlFact]
    public async Task Concesiones_Compatibles_Incompatibles_Precedencia_Restablecer()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.Admin();
        var caja = await e.Crear(new[] { "CAJA" }, "cp" + s);
        var mec = await e.Crear(new[] { "MECANICO" }, "mp" + s);
        // Incompatibles: administrativas, reservadas, inertes, sin clasificar, de otro rol.
        foreach (var p in new[] { "STOCK_CREAR", "AUDITORIA_VER", "USUARIO_PERMISOS_ADMINISTRAR", "NO_EXISTE_XYZ", "ROL_CREAR" })
            Assert.False((await e.Aplicar(admin, caja.PersonaId, Motivo, (p, AccionPermiso.Permitir))).Exitoso, p);
        Assert.False((await e.Aplicar(admin, mec.PersonaId, Motivo, ("STOCK_VER", AccionPermiso.Permitir))).Exitoso);   // sólo CAJA
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaPatentes WHERE PersonaId IN ({caja.PersonaId},{mec.PersonaId})"));
        // Compatible: CATEGORIA_VER a MECANICO.
        var cat = await e.Tiene(mec.UsuarioId, "CATEGORIA_VER");
        output.WriteLine($"MECANICO ya hereda CATEGORIA_VER: {cat}");
        // No hay nada que denegar sobre lo que no se hereda; no se puede conceder lo ya heredado.
        Assert.False((await e.Aplicar(admin, caja.PersonaId, Motivo, ("ROL_CREAR", AccionPermiso.Denegar))).Exitoso);
        Assert.False((await e.Aplicar(admin, caja.PersonaId, Motivo, ("PAGO_REGISTRAR", AccionPermiso.Permitir))).Exitoso);
        // Concesión + denegación + restablecimiento.
        Assert.True((await e.Aplicar(admin, caja.PersonaId, Motivo, ("STOCK_VER", AccionPermiso.Permitir), ("PAGO_REGISTRAR", AccionPermiso.Denegar))).Exitoso);
        Assert.True(await e.Tiene(caja.UsuarioId, "STOCK_VER")); Assert.False(await e.Tiene(caja.UsuarioId, "PAGO_REGISTRAR"));
        // Denegar lo concedido exige antes restablecer; restablecer devuelve la herencia.
        Assert.False((await e.Aplicar(admin, caja.PersonaId, Motivo, ("STOCK_VER", AccionPermiso.Denegar))).Exitoso);
        Assert.True((await e.Aplicar(admin, caja.PersonaId, Motivo, ("PAGO_REGISTRAR", AccionPermiso.Heredar))).Exitoso);
        Assert.True(await e.Tiene(caja.UsuarioId, "PAGO_REGISTRAR"));
        var huellaReset = await e.Huella(admin, caja.PersonaId);
        var reset = await e.Usar(admin, async sp => await sp.GetRequiredService<PermisosIndividualesService>()
            .RestablecerTodoAsync(admin, caja.PersonaId, Motivo, huellaReset));
        Assert.True(reset.Exitoso, reset.Mensaje);
        Assert.False(await e.Tiene(caja.UsuarioId, "STOCK_VER"));
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaPatentes WHERE PersonaId={caja.PersonaId}"));
        Assert.Empty(await e.Errores());
    }

    [SegSqlFact]
    public async Task Protecciones_AutoedicionAdminCliente_Motivo_Huella_Lote_ActorNoAdmin()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.Admin();
        var adminPersona = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={admin}");
        var caja = await e.Crear(new[] { "CAJA" }, "pr" + s);
        var cliente = await e.Crear(new[] { "CLIENTE" }, "cl" + s);
        var otroAdmin = await e.Crear(new[] { "ADMIN" }, "ad" + s);
        Assert.False((await e.Aplicar(admin, adminPersona, Motivo, ("PAGO_REGISTRAR", AccionPermiso.Denegar))).Exitoso);   // autoedición
        Assert.False((await e.Aplicar(admin, otroAdmin.PersonaId, Motivo, ("PAGO_REGISTRAR", AccionPermiso.Denegar))).Exitoso);   // ADMIN
        Assert.False((await e.Aplicar(admin, cliente.PersonaId, Motivo, ("CLIENTE_TURNO_VER", AccionPermiso.Denegar))).Exitoso);   // CLIENTE
        // Actor sin autoridad: CAJA y un ADMIN sin la patente reservada no existe (el bypass ADMIN la incluye); CAJA no puede.
        Assert.False((await e.Aplicar(caja.UsuarioId, caja.PersonaId, Motivo, ("PAGO_REGISTRAR", AccionPermiso.Denegar))).Exitoso);
        var otraCaja = await e.Crear(new[] { "CAJA" }, "pq" + s);
        Assert.Equal("Acceso denegado.", (await e.Aplicar(caja.UsuarioId, otraCaja.PersonaId, Motivo, ("PAGO_REGISTRAR", AccionPermiso.Denegar))).Mensaje);
        // Motivo: corto, vacío, control, etiqueta HTML.
        foreach (var m in new[] { "corto", "", "   ", "motivo\nmultilinea valido", "<b>motivo largo valido</b>", new string('a', 251) })
            Assert.False((await e.Aplicar(admin, caja.PersonaId, m, ("PAGO_REGISTRAR", AccionPermiso.Denegar))).Exitoso, m);
        // Huella obsoleta (concurrencia lógica) y límite de lote.
        var h = await e.Huella(admin, caja.PersonaId);
        Assert.True((await e.Aplicar(admin, caja.PersonaId, Motivo, ("PAGO_REGISTRAR", AccionPermiso.Denegar))).Exitoso);
        var viejo = await e.Usar(admin, sp => sp.GetRequiredService<PermisosIndividualesService>()
            .AplicarAsync(admin, caja.PersonaId, new[] { new CambioPermiso("FACTURA_CREAR", AccionPermiso.Denegar) }, Motivo, h));
        Assert.False(viejo.Exitoso);
        Assert.True(await e.Tiene(caja.UsuarioId, "FACTURA_CREAR"));
        var lote = Enumerable.Range(0, 51).Select(i => new CambioPermiso("P" + i, AccionPermiso.Denegar)).ToList();
        var huellaLote = await e.Huella(admin, caja.PersonaId);
        Assert.False((await e.Usar(admin, async sp => await sp.GetRequiredService<PermisosIndividualesService>()
            .AplicarAsync(admin, caja.PersonaId, lote, Motivo, huellaLote))).Exitoso);
        // Los rechazos posteriores a la autoridad quedan auditados.
        Assert.True(await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='PERMISO_INDIVIDUAL_RECHAZADO' AND EntidadId={adminPersona}") >= 1);
        Assert.Empty(await e.Errores());
    }

    [SegSqlFact]
    public async Task CambiosDeRolYEstado_RevocanConcesiones_ConservanDenegaciones_AdminLimpia()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.Admin();
        var multi = await e.Crear(new[] { "CAJA", "STOCK" }, "mu" + s);
        Assert.True((await e.Aplicar(admin, multi.PersonaId, Motivo, ("PAGO_REGISTRAR", AccionPermiso.Denegar))).Exitoso);
        Assert.True(await e.Tiene(multi.UsuarioId, "STOCK_VER"));
        var cajaSolo = await e.Crear(new[] { "CAJA" }, "cm" + s);
        var rolMec = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='MECANICO'");
        // Concesión de STOCK_VER (CAJA) y denegación de PAGO_REGISTRAR; al retirar CAJA la concesión se revoca y la denegación permanece.
        var rolCaja = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='CAJA'");
        Assert.True((await e.Aplicar(admin, cajaSolo.PersonaId, Motivo, ("STOCK_VER", AccionPermiso.Permitir), ("PAGO_REGISTRAR", AccionPermiso.Denegar))).Exitoso);
        Assert.True((await e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().AsignarRolAsync(cajaSolo.PersonaId, rolMec, admin))).Exitoso);
        var q = await e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().QuitarRolAsync(cajaSolo.PersonaId, rolCaja, admin));
        Assert.True(q.Exitoso, q.Mensaje);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaPatentes pp JOIN Patentes p ON p.Id=pp.PatenteId WHERE pp.PersonaId={cajaSolo.PersonaId} AND p.Nombre='STOCK_VER'"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaPatentes pp JOIN Patentes p ON p.Id=pp.PatenteId WHERE pp.PersonaId={cajaSolo.PersonaId} AND p.Nombre='PAGO_REGISTRAR' AND pp.Efecto=2"));
        // Reasignar el rol NO reactiva la concesión revocada.
        var a = await e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().AsignarRolAsync(cajaSolo.PersonaId, rolCaja, admin));
        Assert.True(a.Exitoso, a.Mensaje);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaPatentes pp JOIN Patentes p ON p.Id=pp.PatenteId WHERE pp.PersonaId={cajaSolo.PersonaId} AND p.Nombre='STOCK_VER'"));
        Assert.False(await e.Tiene(cajaSolo.UsuarioId, "PAGO_REGISTRAR"));   // la denegación sobrevivió y vuelve a surtir efecto con el rol
        Assert.True(await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='PERMISO_INDIVIDUAL_REVOCADO' AND EntidadId={cajaSolo.PersonaId}") == 1);
        // Asignar ADMIN elimina toda excepción.
        var rolAdmin = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='ADMIN'");
        var aa = await e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().AsignarRolAsync(multi.PersonaId, rolAdmin, admin));
        Assert.True(aa.Exitoso, aa.Mensaje);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaPatentes WHERE PersonaId={multi.PersonaId}"));
        // Desactivar la persona revoca concesiones y mantiene denegaciones.
        var tgt = await e.Crear(new[] { "CAJA" }, "de" + s);
        Assert.True((await e.Aplicar(admin, tgt.PersonaId, Motivo, ("STOCK_VER", AccionPermiso.Permitir), ("PAGO_REGISTRAR", AccionPermiso.Denegar))).Exitoso);
        var d = await e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().DesactivarAsync(tgt.PersonaId, admin));
        Assert.True(d.Exitoso, d.Mensaje);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaPatentes WHERE PersonaId={tgt.PersonaId} AND Efecto=1"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaPatentes WHERE PersonaId={tgt.PersonaId} AND Efecto=2"));
        Assert.Empty(await e.Errores());
    }

    [SegSqlFact]
    public async Task Integridad_Alteracion_Directa_Se_Detecta_Y_Restricciones()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.Admin();
        var c = await e.Crear(new[] { "CAJA" }, "ig" + s);
        Assert.True((await e.Aplicar(admin, c.PersonaId, Motivo, ("PAGO_REGISTRAR", AccionPermiso.Denegar))).Exitoso);
        Assert.Empty(await e.Errores());
        await e.Sql($"UPDATE PersonaPatentes SET Efecto=1 WHERE PersonaId={c.PersonaId}");
        Assert.Contains("PersonaPatentes:DVH_INVALIDO", await e.Errores());
        await e.Sql($"UPDATE PersonaPatentes SET Efecto=2 WHERE PersonaId={c.PersonaId}");
        Assert.Empty(await e.Errores());
        await e.Sql($"UPDATE PersonaPatentes SET Motivo=N'alterado a mano' WHERE PersonaId={c.PersonaId}");
        Assert.Contains("PersonaPatentes:DVH_INVALIDO", await e.Errores());
        await e.Sql($"UPDATE PersonaPatentes SET Motivo=N'{Motivo}' WHERE PersonaId={c.PersonaId}");
        Assert.Empty(await e.Errores());
        var respaldo = "RespaldoPP_" + s;
        await e.Sql($"SELECT * INTO {respaldo} FROM PersonaPatentes WHERE PersonaId={c.PersonaId}");
        await e.Sql($"DELETE FROM PersonaPatentes WHERE PersonaId={c.PersonaId}");
        Assert.Contains("PersonaPatentes:DVV_INVALIDO", await e.Errores());   // borrado directo: el vertical lo delata
        await e.Sql($"INSERT PersonaPatentes SELECT * FROM {respaldo}; DROP TABLE {respaldo};");
        Assert.Empty(await e.Errores());
        // Restricciones de la base (no confiar sólo en la aplicación).
        await Assert.ThrowsAsync<SqlException>(() => e.Sql($"INSERT PersonaPatentes (PersonaId,PatenteId,Efecto,Motivo,FechaUtc,OtorgadoPorUsuarioId) VALUES ({c.PersonaId},(SELECT TOP 1 Id FROM Patentes),3,N'{Motivo}',SYSUTCDATETIME(),{admin})"));
        await Assert.ThrowsAsync<SqlException>(() => e.Sql($"INSERT PersonaPatentes (PersonaId,PatenteId,Efecto,Motivo,FechaUtc,OtorgadoPorUsuarioId) VALUES ({c.PersonaId},(SELECT TOP 1 Id FROM Patentes),1,N'corto',SYSUTCDATETIME(),{admin})"));
        await Assert.ThrowsAsync<SqlException>(() => e.Sql($"INSERT PersonaPatentes (PersonaId,PatenteId,Efecto,Motivo,FechaUtc,OtorgadoPorUsuarioId) VALUES (-5,(SELECT TOP 1 Id FROM Patentes),1,N'{Motivo}',SYSUTCDATETIME(),{admin})"));
    }

    // ===== Exclusividad de CLIENTE (regla de dominio): CLIENTE no convive con ningún otro rol, ni en el historial =====
    private static async Task<int> RolId(Entorno e, string nombre) => await e.Escalar<int>($"SELECT Id FROM Roles WHERE Nombre='{nombre}'");
    private static Persona NuevaPersona(string prefijo) => new()
    { Nombre = prefijo, Apellido = "Excl", Dni = "6" + Random.Shared.NextInt64(10_000_000, 99_999_999), Telefono = "1100000000", Email = prefijo + "@example.invalid", Activo = true };

    [SegSqlFact]
    public async Task Exclusividad_Cliente_RechazaCualquierCombinacion_SinResiduos_YPermiteRolesInternosCompatibles()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.Admin();
        var cliente = await RolId(e, "CLIENTE");
        foreach (var rol in new[] { "ADMIN", "CAJA", "MECANICO", "STOCK" })
        {
            var rolId = await RolId(e, rol);
            // a) Alta directa de una persona con CLIENTE + rol interno (llamada directa al contexto, sin servicios).
            var personasAntes = await e.Escalar<int>("SELECT COUNT(*) FROM Personas");
            var rolesAntes = await e.Escalar<int>("SELECT COUNT(*) FROM PersonaRoles");
            await using (var db = e.Ctx())
            {
                var p = NuevaPersona($"xa{rol[..2]}{s}");
                p.Roles.Add(new PersonaRol { RolId = cliente, FechaAlta = DateTime.Now });
                p.Roles.Add(new PersonaRol { RolId = rolId, FechaAlta = DateTime.Now });
                db.Personas.Add(p);
                await Assert.ThrowsAsync<MecaniCar360.Data.ExclusividadClienteException>(() => db.SaveChangesAsync());
                // Regla de negocio, no falla de integridad: el mismo contexto sigue siendo utilizable para una operación válida.
                db.ChangeTracker.Clear();
                var valida = NuevaPersona($"xv{rol[..2]}{s}");
                valida.Roles.Add(new PersonaRol { RolId = rolId, FechaAlta = DateTime.Now });
                db.Personas.Add(valida);
                await db.SaveChangesAsync();
                personasAntes++; rolesAntes++;
            }
            Assert.Equal(personasAntes, await e.Escalar<int>("SELECT COUNT(*) FROM Personas"));
            Assert.Equal(rolesAntes, await e.Escalar<int>("SELECT COUNT(*) FROM PersonaRoles"));

            // b) Rol interno agregado a un cliente existente.
            var cli = await e.Crear(new[] { "CLIENTE" }, $"xc{rol[..2]}{s}");
            await using (var db = e.Ctx())
            {
                db.PersonaRoles.Add(new PersonaRol { PersonaId = cli.PersonaId, RolId = rolId, FechaAlta = DateTime.Now });
                await Assert.ThrowsAsync<MecaniCar360.Data.ExclusividadClienteException>(() => db.SaveChangesAsync());
            }
            Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaRoles WHERE PersonaId={cli.PersonaId}"));

            // c) CLIENTE agregado a un empleado existente.
            var emp = await e.Crear(new[] { rol }, $"xe{rol[..2]}{s}");
            await using (var db = e.Ctx())
            {
                db.PersonaRoles.Add(new PersonaRol { PersonaId = emp.PersonaId, RolId = cliente, FechaAlta = DateTime.Now });
                await Assert.ThrowsAsync<MecaniCar360.Data.ExclusividadClienteException>(() => db.SaveChangesAsync());
            }
            Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaRoles WHERE PersonaId={emp.PersonaId}"));

            // d) Por los servicios (POST manipulado = mismos servicios con identificadores forjados): rechazado y sin cambios.
            var r1 = await e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().AsignarRolAsync(cli.PersonaId, rolId, admin));
            Assert.False(r1.Exitoso);
            var r2 = await e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().AsignarRolAsync(emp.PersonaId, cliente, admin));
            Assert.False(r2.Exitoso);
            Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaRoles WHERE PersonaId={cli.PersonaId}"));
            Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaRoles WHERE PersonaId={emp.PersonaId}"));
            // Los intentos contra la exclusividad quedan auditados con los mecanismos existentes.
            Assert.True(await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='ROL_ASIGNACION_RECHAZADA' AND Resultado='Rechazado' AND EntidadId IN ({cli.PersonaId},{emp.PersonaId})") >= 2);
        }
        // e) Roles internos compatibles entre sí: permitidos (alta y asignación por el servicio).
        var multi = await e.Crear(new[] { "CAJA", "STOCK" }, "xm" + s);
        var rr = await e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().AsignarRolAsync(multi.PersonaId, RolId(e, "MECANICO").Result, admin));
        Assert.True(rr.Exitoso, rr.Mensaje);
        Assert.Equal(3, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaRoles WHERE PersonaId={multi.PersonaId} AND FechaBaja IS NULL"));
        Assert.Empty(await e.Errores());
    }

    [SegSqlFact]
    public async Task Exclusividad_Cliente_CualquierRolFuturo_YHistorialNoHabilitaConversion()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var cliente = await RolId(e, "CLIENTE");
        // Un rol interno futuro cualquiera (se crea y se elimina por EF para no alterar el catálogo de la base compartida).
        int futuro;
        await using (var db = e.Ctx()) { var r = new Rol { Nombre = "FUTURO_" + s, Activo = true, FechaCreacion = DateTime.Now }; db.Roles.Add(r); await db.SaveChangesAsync(); futuro = r.Id; }
        try
        {
            await using (var db = e.Ctx())
            {
                var p = NuevaPersona("xf" + s);
                p.Roles.Add(new PersonaRol { RolId = cliente, FechaAlta = DateTime.Now });
                p.Roles.Add(new PersonaRol { RolId = futuro, FechaAlta = DateTime.Now });
                db.Personas.Add(p);
                await Assert.ThrowsAsync<MecaniCar360.Data.ExclusividadClienteException>(() => db.SaveChangesAsync());
            }
            // Historial: un empleado cuyos roles internos se retiraron NO puede pasar a CLIENTE, ni reactivar roles un cliente.
            var emp = await e.Crear(new[] { "CAJA", "STOCK" }, "xh" + s);
            await using (var db = e.Ctx())
            {
                foreach (var pr in await db.PersonaRoles.Where(x => x.PersonaId == emp.PersonaId).ToListAsync()) pr.FechaBaja = DateTime.Now;
                await db.SaveChangesAsync();   // retirar roles está permitido
            }
            await using (var db = e.Ctx())
            {
                db.PersonaRoles.Add(new PersonaRol { PersonaId = emp.PersonaId, RolId = cliente, FechaAlta = DateTime.Now });
                await Assert.ThrowsAsync<MecaniCar360.Data.ExclusividadClienteException>(() => db.SaveChangesAsync());
            }
            // Reactivar una asignación interna retirada sigue siendo posible mientras no exista CLIENTE.
            await using (var db = e.Ctx())
            {
                var pr = await db.PersonaRoles.FirstAsync(x => x.PersonaId == emp.PersonaId);
                pr.FechaBaja = null; await db.SaveChangesAsync();
            }
            Assert.Empty(await e.Errores());
        }
        finally
        {
            await using var db = e.Ctx();
            var r = await db.Roles.SingleOrDefaultAsync(x => x.Id == futuro);
            if (r != null) { db.Roles.Remove(r); await db.SaveChangesAsync(); }
        }
    }

    [SegSqlFact]
    public async Task Exclusividad_Cliente_AsignacionesConcurrentesIncompatibles_SoloUnaGana()
    {
        await using var e = Entorno.Crear();
        var cliente = await RolId(e, "CLIENTE"); var stock = await RolId(e, "STOCK");
        for (var i = 0; i < 4; i++)
        {
            int personaId;
            await using (var db = e.Ctx()) { var p = NuevaPersona($"xk{i}" + Guid.NewGuid().ToString("N")[..6]); db.Personas.Add(p); await db.SaveChangesAsync(); personaId = p.Id; }
            using var barrera = new Barrier(2);
            async Task<bool> Intentar(int rolId)
            {
                await using var db = e.Ctx();
                db.PersonaRoles.Add(new PersonaRol { PersonaId = personaId, RolId = rolId, FechaAlta = DateTime.Now });
                barrera.SignalAndWait();
                try { await db.SaveChangesAsync(); return true; }
                catch (MecaniCar360.Data.ExclusividadClienteException) { return false; }
            }
            var resultados = await Task.WhenAll(Task.Run(() => Intentar(cliente)), Task.Run(() => Intentar(stock)));
            Assert.Equal(1, resultados.Count(x => x));
            Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaRoles WHERE PersonaId={personaId}"));
        }
        Assert.Empty(await e.Errores());
    }

    [SegSqlFact]
    public async Task Exclusividad_Cliente_CombinacionHeredadaInvalida_NoObtieneAutorizaciones_NiAdministraExcepciones()
    {
        // Dato inválido simulado (un legado que la regla actual ya no permite crear): se altera a propósito con SQL en la base
        // descartable y se restaura. Nunca se recalcula DVH para legitimarlo.
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.Admin();
        var emp = await e.Crear(new[] { "ADMIN", "CAJA" }, "xi" + s);
        var cliente = await RolId(e, "CLIENTE");
        Assert.True(await e.Tiene(emp.UsuarioId, "PAGO_VER"));
        await e.Sql($"INSERT PersonaRoles (PersonaId,RolId,FechaAlta,DVH) VALUES ({emp.PersonaId},{cliente},SYSDATETIME(),'{new string('A', 64)}')");
        try
        {
            // Sin autorizaciones por unión de roles, bypass ADMIN ni excepciones.
            Assert.False(await e.Tiene(emp.UsuarioId, "PAGO_VER"));
            Assert.False(await e.Usar(emp.UsuarioId, sp => sp.GetRequiredService<PermisoService>().EsAdministradorAsync(emp.UsuarioId)));
            var r = await e.Aplicar(admin, emp.PersonaId, Motivo, ("PAGO_REGISTRAR", AccionPermiso.Denegar));
            Assert.False(r.Exitoso);
            Assert.Contains("incompatible", r.Mensaje);
            Assert.Contains("PersonaRoles:DVH_INVALIDO", await e.Errores());   // el dato inválido insertado a mano se detecta
        }
        finally { await e.Sql($"DELETE PersonaRoles WHERE PersonaId={emp.PersonaId} AND RolId={cliente}"); }
        Assert.Empty(await e.Errores());
    }

    [SegSqlFact]
    public async Task Auditoria_MuestraNombreActualDeLaPersona_SinConsultasPorFila()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.Admin();
        var personas = new List<(int UsuarioId, int PersonaId)>();
        for (var i = 0; i < 4; i++)
        {
            var p = await e.Crear(new[] { "CAJA" }, $"au{i}{s}");
            Assert.True((await e.Aplicar(admin, p.PersonaId, Motivo, ("PAGO_REGISTRAR", AccionPermiso.Denegar))).Exitoso);
            personas.Add(p);
        }
        async Task<(int Consultas, List<MecaniCar360.Models.ViewModels.AuditoriaConsultaViewModel> Filas)> Consultar(MecaniCar360.Models.ViewModels.AuditoriaFiltroViewModel filtro)
        {
            var cont = new Contador();
            await using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(e.Cs).AddInterceptors(cont).Options);
            var r = await AuditoriaConsultaTests.Servicio(db, admin).ConsultarAsync(admin, filtro);
            Assert.True(r.Exitoso);
            return (cont.Consultas, r.Data!.Registros);
        }
        var una = await Consultar(new() { Accion = "PERMISO_INDIVIDUAL_DENEGADO", Entidad = "Persona", EntidadId = personas[0].PersonaId });
        var varias = await Consultar(new() { Accion = "PERMISO_INDIVIDUAL_DENEGADO", Desde = DateTime.UtcNow.Date });
        Assert.Single(una.Filas);
        Assert.True(varias.Filas.Count(f => f.EntidadId.HasValue && personas.Any(p => p.PersonaId == f.EntidadId)) >= 4);
        foreach (var f in varias.Filas.Where(f => f.Entidad == "Persona" && f.EntidadId.HasValue))
        {
            var esperado = await e.Escalar<string>($"SELECT CONCAT(Nombre,' ',Apellido) FROM Personas WHERE Id={f.EntidadId}");
            Assert.Equal(esperado, f.PersonaNombreActual);
            Assert.Equal("Persona", f.Entidad); // el registro histórico conserva su identificador
        }
        Assert.Equal(una.Consultas, varias.Consultas); // una consulta de nombres por página, sin importar el número de filas
        output.WriteLine($"Consultas SQL: 1 fila={una.Consultas}; {varias.Filas.Count} filas={varias.Consultas}");
    }

    [SegSqlFact]
    public async Task Auditoria_Exportacion_IncluyeNombreActual_ConservaIdentificador_SinConsultasPorFila()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.Admin();
        var personas = new List<(int UsuarioId, int PersonaId)>();
        for (var i = 0; i < 4; i++)
        {
            var p = await e.Crear(new[] { "CAJA" }, $"ax{i}{s}");
            Assert.True((await e.Aplicar(admin, p.PersonaId, Motivo, ("PAGO_REGISTRAR", AccionPermiso.Denegar))).Exitoso);
            personas.Add(p);
        }
        async Task<(int Consultas, AuditoriaExportacion Datos)> Exportar(MecaniCar360.Models.ViewModels.AuditoriaFiltroViewModel filtro)
        {
            var cont = new Contador();
            await using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(e.Cs).AddInterceptors(cont).Options);
            var r = await AuditoriaConsultaTests.Servicio(db, admin).ExportarAsync(admin, filtro);
            Assert.True(r.Exitoso);
            return (cont.Consultas, r.Data!);
        }
        var una = await Exportar(new() { Accion = "PERMISO_INDIVIDUAL_DENEGADO", Entidad = "Persona", EntidadId = personas[0].PersonaId });
        var varias = await Exportar(new() { Accion = "PERMISO_INDIVIDUAL_DENEGADO", Desde = DateTime.UtcNow.Date });
        Assert.True(varias.Datos.Registros.Count >= 4);
        foreach (var f in varias.Datos.Registros.Where(f => f.Entidad == "Persona" && f.EntidadId.HasValue))
            Assert.Equal(await e.Escalar<string>($"SELECT CONCAT(Nombre,' ',Apellido) FROM Personas WHERE Id={f.EntidadId}"), f.PersonaNombreActual);
        Assert.Equal(una.Consultas, varias.Consultas); // misma cantidad de consultas con 1 o con N filas
        using var libro = new ClosedXML.Excel.XLWorkbook(new MemoryStream(AuditoriaArchivos.Excel(varias.Datos, DateTime.Now)));
        var h = libro.Worksheet(1);
        Assert.Equal("Nombre actual de la persona", h.Cell(7, 12).GetString());
        Assert.Equal(varias.Datos.Registros[0].EntidadId, varias.Datos.Registros[0].EntidadId.HasValue ? (int?)h.Cell(8, 9).GetValue<int>() : null); // el identificador se conserva
        Assert.Contains(Enumerable.Range(8, varias.Datos.Registros.Count), fila => !string.IsNullOrEmpty(h.Cell(fila, 12).GetString()));
        using var pdf = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(AuditoriaArchivos.Pdf(varias.Datos, DateTime.Now)), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.True(pdf.PageCount >= 1);
    }

    [SegSqlFact]
    public async Task Medicion_Consultas_PermisoService_ConYSinExcepciones()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.Admin();
        var sin = await e.Crear(new[] { "CAJA" }, "ms" + s);
        var con = await e.Crear(new[] { "CAJA" }, "mc" + s);
        Assert.True((await e.Aplicar(admin, con.PersonaId, Motivo, ("STOCK_VER", AccionPermiso.Permitir), ("PAGO_REGISTRAR", AccionPermiso.Denegar))).Exitoso);
        async Task<int> Medir(int usuario)
        {
            var cont = new Contador();
            await using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(e.Cs).AddInterceptors(cont).Options);
            var ps = new PermisoService(db);
            for (var i = 0; i < 40; i++) await ps.TienePermisoAsync(usuario, i % 2 == 0 ? "PAGO_VER" : "STOCK_VER");
            return cont.Consultas;
        }
        var mSin = await Medir(sin.UsuarioId); var mCon = await Medir(con.UsuarioId);
        output.WriteLine($"MEDICIÓN consultas SQL para 40 verificaciones (una petición): sin excepciones={mSin}; con excepciones={mCon}");
        Assert.True(mCon <= mSin + 1, $"La carga de excepciones debe añadir a lo sumo una consulta (sin={mSin}, con={mCon}).");
    }

    [SegSqlFact]
    public async Task Division_DesdeBaseLegada_ConservaAutorizacionesPorRol()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.Admin();
        var antes = await Task.Run(() => { using var db = e.Ctx(); return DivisionPatentes.EfectivasPorRol(db); });
        // Reconstruir el catálogo LEGADO por EF: una sola STOCK_MOVIMIENTO en las familias de las cuatro nuevas; sin STOCK_PROVEEDOR_MODIFICAR.
        var nuevas = new[] { "STOCK_MOVIMIENTO_VER", "STOCK_INGRESO_REGISTRAR", "STOCK_SALIDA_REGISTRAR", "STOCK_AJUSTE_REGISTRAR" };
        var usuario = await e.Crear(new[] { "STOCK" }, "dv" + s);
        await Task.Run(() =>
        {
            using var db = e.Ctx();
            db.PersonaPatentes.RemoveRange(db.PersonaPatentes.Where(x => nuevas.Contains(x.Patente.Nombre) || x.Patente.Nombre == "STOCK_PROVEEDOR_MODIFICAR").ToList());
            db.SaveChanges();
            var legada = new Patente { Nombre = "STOCK_MOVIMIENTO", Activo = true };
            db.Patentes.Add(legada); db.SaveChanges();
            var familias = db.FamiliaPatentes.Where(fp => nuevas.Contains(fp.Patente.Nombre)).Select(fp => fp.FamiliaId).Distinct().ToList();
            foreach (var f in familias) db.FamiliaPatentes.Add(new FamiliaPatente { FamiliaId = f, PatenteId = legada.Id });
            db.FamiliaPatentes.RemoveRange(db.FamiliaPatentes.Where(fp => nuevas.Contains(fp.Patente.Nombre) || fp.Patente.Nombre == "STOCK_PROVEEDOR_MODIFICAR").ToList());
            db.Patentes.RemoveRange(db.Patentes.Where(p => nuevas.Contains(p.Nombre) || p.Nombre == "STOCK_PROVEEDOR_MODIFICAR").ToList());
            db.SaveChanges();
        });
        var legadoPorRol = await Task.Run(() => { using var db = e.Ctx(); return DivisionPatentes.EfectivasPorRol(db); });
        Assert.Contains("STOCK_MOVIMIENTO", legadoPorRol["STOCK"]);
        Assert.DoesNotContain("STOCK_INGRESO_REGISTRAR", legadoPorRol["STOCK"]);

        var divisionesPrevias = await e.Escalar<int>("SELECT COUNT(*) FROM Auditorias WHERE Accion='CATALOGO_PATENTE_DIVIDIDA' AND Descripcion LIKE 'STOCK_MOVIMIENTO%'");
        await Task.Run(() => { using var db = e.Ctx(); InicializadorBD.InicializarSeguridad(db); });
        await Task.Run(() => { using var db = e.Ctx(); InicializadorBD.InicializarSeguridad(db); });   // idempotente

        var despues = await Task.Run(() => { using var db = e.Ctx(); return DivisionPatentes.EfectivasPorRol(db); });
        foreach (var (rol, previas) in antes)
            Assert.True(previas.SetEquals(despues[rol]), $"El rol {rol} cambió de alcance tras la división.");
        Assert.Equal(0, await e.Escalar<int>("SELECT COUNT(*) FROM Patentes WHERE Nombre='STOCK_MOVIMIENTO'"));
        Assert.Equal(divisionesPrevias + 1, await e.Escalar<int>("SELECT COUNT(*) FROM Auditorias WHERE Accion='CATALOGO_PATENTE_DIVIDIDA' AND Descripcion LIKE 'STOCK_MOVIMIENTO%'"));
        Assert.True(await e.Tiene(usuario.UsuarioId, "STOCK_INGRESO_REGISTRAR"));
        Assert.Empty(await e.Errores());
    }
}
