using System.Security.Claims;
using System.Data.Common;
using System.Net.Mail;
using MecaniCar360.Data;
using MecaniCar360.Data.Integridad;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using MecaniCar360.Models.ViewModels;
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

// Opt-in. Sólo contra una base AISLADA Y DESCARTABLE creada por tests/MecaniCar360.ConcurrencySetup (prepare).
// Variable: MC360_SEG_CONNECTION. Jamás MecaniCar360 ni MecaniCar360_Documentacion. Sin correo real (doble de envío).
// La semilla del recorrido manual sólo corre con conexión aislada Y contraseña de prueba definidas; si no, se OMITE (no cuenta como aprobada).
public sealed class SeedUiFactAttribute : FactAttribute
{
    public SeedUiFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("MC360_SEG_CONNECTION") == null || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MC360_UI_PASSWORD")))
            Skip = "Requiere MC360_SEG_CONNECTION y MC360_UI_PASSWORD (semilla del recorrido manual).";
    }
}

public sealed class SegSqlFactAttribute : FactAttribute
{
    public SegSqlFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("MC360_SEG_CONNECTION") == null)
            Skip = "Requiere MC360_SEG_CONNECTION apuntando a una base aislada MecaniCar360_Concurrency_<GUID>.";
    }
}

[Collection(BaseSeguridadCompartida.Nombre)]
public sealed class SeguridadCatalogoSqlTests(ITestOutputHelper output)
{
    private static readonly string[] Retiradas =
        { "DIAGNOSTICO_FINALIZAR", "ENTREGA_REGISTRAR", "PRESUPUESTO_APROBAR", "PRESUPUESTO_RECHAZAR", "STOCK_ALERTAS" };

    private sealed class Contador : DbCommandInterceptor
    {
        public int Consultas;
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand c,
            CommandEventData e, InterceptionResult<DbDataReader> r, CancellationToken ct = default)
        { Interlocked.Increment(ref Consultas); return base.ReaderExecutingAsync(c, e, r, ct); }
        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand c,
            CommandEventData e, InterceptionResult<object> r, CancellationToken ct = default)
        { Interlocked.Increment(ref Consultas); return base.ScalarExecutingAsync(c, e, r, ct); }
    }

    private sealed class CorreoDoble(IConfiguration config) : EmailService(config)
    {
        public List<string> Destinos { get; } = new();
        public Func<bool>? TransaccionAbierta;
        public bool HuboTransaccionAbierta;
        public bool Falla;
        public Func<Task>? AlEnviar;
        public Exception? Excepcion;
        public string? Cuerpo;
        protected override async Task EnviarMensajeAsync(SmtpClient smtp, MailMessage mail)
        {
            if (TransaccionAbierta?.Invoke() == true) HuboTransaccionAbierta = true;
            if (Falla) throw new InvalidOperationException("SMTP simulado caído.");
            Cuerpo = mail.Body;
            Destinos.Add(mail.To.Single().Address);
            if (AlEnviar != null) await AlEnviar();
            if (Excepcion != null) throw Excepcion;
        }
    }

    private sealed class Superposicion<R>
    {
        public R? A, B;
        public bool SeSuperpuso;
        public bool BloqueoSqlObservado;
    }

    private sealed class PausaEnTransaccion : DbCommandInterceptor
    {
        public TaskCompletionSource Dentro { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Liberar { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int usado;
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand c,
            CommandEventData e, InterceptionResult<DbDataReader> r, CancellationToken ct = default)
        {
            if (e.Context?.Database.CurrentTransaction != null && Interlocked.Exchange(ref usado, 1) == 0)
            {
                Dentro.TrySetResult();
                await Liberar.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
            }
            return r;
        }
    }

    private sealed class Entorno : IAsyncDisposable
    {
        public string Cs = "";
        public DbContextOptions<MecaniCarContext> Opciones = null!;
        public CorreoDoble Correo = null!;
        public ServiceProvider Servicios = null!;
        public Contador Contador = new();
        public IConfiguration Config = null!;

        public static Entorno Crear()
        {
            var cs = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("MC360_SEG_CONNECTION"));
            Assert.True(cs.DataSource == @"BOOK-JKTL5UI49E\CABRALPEDRO" && cs.InitialCatalog.StartsWith("MecaniCar360_Concurrency_")
                && cs.IntegratedSecurity, "Sólo una base aislada MecaniCar360_Concurrency_<GUID> está permitida.");
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Invitaciones:UrlBase"] = "http://localhost:5190", ["Smtp:Host"] = "127.0.0.1", ["Smtp:Port"] = "1",
                ["Smtp:User"] = "fixture@example.invalid", ["Smtp:Password"] = "fixture", ["Smtp:EnableSsl"] = "false",
                ["ConfiguracionTaller:MinutosAnticipoIngreso"] = "1000000" // turnos de prueba futuros
            }).Build();
            var e = new Entorno { Cs = cs.ConnectionString };
            e.Opciones = new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(cs.ConnectionString).Options;
            e.Correo = new CorreoDoble(config);
            e.Config = config;
            e.Servicios = new ServiceCollection().AddLogging().AddHttpContextAccessor()
                .AddDbContext<MecaniCarContext>(b => b.UseSqlServer(cs.ConnectionString).AddInterceptors(e.Contador))
                .AddSingleton<IConfiguration>(config).AddSingleton<EmailService>(e.Correo)
                .AddScoped<PermisoService>().AddScoped<AuditoriaService>().AddScoped<UsuarioService>()
                .AddScoped<PersonaService>().AddScoped<AltaPersonalService>().AddScoped<ConsultaPermisosService>().AddScoped<PermisosIndividualesService>()
                .AgregarTaller()
                .BuildServiceProvider();
            return e;
        }

        // Proveedor independiente para un participante: su propia cadena (Application Name distinto) e interceptores.
        public ServiceProvider Construir(string appName, params IInterceptor[] interceptores)
        {
            var cs2 = new SqlConnectionStringBuilder(Cs) { ApplicationName = appName }.ConnectionString;
            return new ServiceCollection().AddLogging().AddHttpContextAccessor()
                .AddDbContext<MecaniCarContext>(b => b.UseSqlServer(cs2).AddInterceptors(interceptores))
                .AddSingleton<IConfiguration>(Config).AddSingleton<EmailService>(Correo)
                .AddScoped<PermisoService>().AddScoped<AuditoriaService>().AddScoped<UsuarioService>()
                .AddScoped<PersonaService>().AddScoped<AltaPersonalService>().AddScoped<ConsultaPermisosService>()
                .AgregarTaller()
                .BuildServiceProvider();
        }

        // Superposición demostrada: A se detiene DENTRO de su transacción (tras tomar el bloqueo de integridad), B arranca y se observa
        // en sys.dm_exec_requests (sólo lectura) que la sesión de B está bloqueada por SQL; recién entonces se libera A.
        public async Task<Superposicion<R>> Superponer<R>(int actorA, Func<IServiceProvider, Task<R>> opA, int actorB, Func<IServiceProvider, Task<R>> opB)
        {
            var appA = "MC360_A_" + Guid.NewGuid().ToString("N")[..10];
            var appB = "MC360_B_" + Guid.NewGuid().ToString("N")[..10];
            var pausa = new PausaEnTransaccion();
            await using var spA = Construir(appA, pausa);
            await using var spB = Construir(appB);
            static async Task<R> Ejecutar(ServiceProvider sp, int actor, Func<IServiceProvider, Task<R>> op)
            {
                using var scope = sp.CreateScope();
                scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
                { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, actor.ToString()) }, "fixture")) };
                return await op(scope.ServiceProvider);
            }
            var tA = Task.Run(() => Ejecutar(spA, actorA, opA));
            var primero = await Task.WhenAny(pausa.Dentro.Task, tA);
            var res = new Superposicion<R>();
            if (primero == tA) { res.A = await tA; res.SeSuperpuso = false; return res; }   // A terminó sin transacción: no hubo superposición
            var tB = Task.Run(() => Ejecutar(spB, actorB, opB));
            var limite = DateTime.UtcNow.AddSeconds(15);
            while (!tB.IsCompleted && DateTime.UtcNow < limite)
            {
                var bloqueadas = await Escalar<int>($"SELECT COUNT(*) FROM sys.dm_exec_requests r JOIN sys.dm_exec_sessions s ON s.session_id=r.session_id WHERE s.program_name='{appB}' AND r.blocking_session_id<>0");
                if (bloqueadas > 0) { res.BloqueoSqlObservado = true; break; }
                await Task.Delay(50);
            }
            res.SeSuperpuso = true;
            pausa.Liberar.TrySetResult();
            res.A = await tA; res.B = await tB;
            return res;
        }

        public MecaniCarContext NuevoContexto() => new(Opciones);

        public async Task<T> Usar<T>(int actor, Func<IServiceProvider, Task<T>> accion)
        {
            using var scope = Servicios.CreateScope();
            var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
            accessor.HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, actor.ToString()) }, "fixture"))
            };
            try { return await accion(scope.ServiceProvider); } finally { accessor.HttpContext = null; }
        }

        public async Task Sql(string sql)
        {
            await using var c = new SqlConnection(Cs); await c.OpenAsync();
            await using var cmd = c.CreateCommand(); cmd.CommandText = sql; await cmd.ExecuteNonQueryAsync();
        }

        public async Task<T?> Escalar<T>(string sql)
        {
            await using var c = new SqlConnection(Cs); await c.OpenAsync();
            await using var cmd = c.CreateCommand(); cmd.CommandText = sql;
            var v = await cmd.ExecuteScalarAsync();
            return v == null || v is DBNull ? default : (T)Convert.ChangeType(v, typeof(T));
        }

        public async Task<List<string>> ErroresIntegridad()
        {
            await using var db = NuevoContexto();
            var r = await new IntegridadService(db).VerificarAsync();
            return r.Errores.Select(x => $"{x.Entidad}:{x.Tipo}").ToList();
        }

        public async Task<int> CrearUsuario(string rol, string prefijo, string? emailLogin = null, string? clave = null)
        {
            await using var db = NuevoContexto();
            var persona = new Persona
            {
                Nombre = prefijo, Apellido = "Prueba", Dni = "8" + Random.Shared.NextInt64(10_000_000, 99_999_999),
                Telefono = "1100000000", Email = prefijo + "@example.invalid", Activo = true
            };
            persona.Roles.Add(new PersonaRol { Rol = await db.Roles.SingleAsync(r => r.Nombre == rol), FechaAlta = DateTime.Now });
            var usuario = new Usuario
            {
                Persona = persona, Username = prefijo, EmailLogin = emailLogin ?? prefijo + "@example.invalid",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(clave ?? ("Fixture!9a" + Guid.NewGuid().ToString("N"))),
                Activo = true, PrimerLogin = false, FechaCreacion = DateTime.Now
            };
            db.Usuarios.Add(usuario);
            await db.SaveChangesAsync();
            return usuario.Id;
        }

        public ValueTask DisposeAsync() => Servicios.DisposeAsync();
    }

    // Algoritmo ANTERIOR (una consulta por familia), reproducido como oráculo independiente del nuevo.
    private static async Task<HashSet<string>> PatentesLegadoAsync(MecaniCarContext db, int usuarioId)
    {
        var u = await db.Usuarios.Include(x => x.Persona).ThenInclude(p => p.Roles).ThenInclude(pr => pr.Rol)
            .ThenInclude(r => r.Familias).ThenInclude(rf => rf.Familia)
            .FirstAsync(x => x.Id == usuarioId && x.Activo && x.Persona.Activo);
        var pendientes = new Queue<int>(u.Persona.Roles.Where(pr => pr.FechaBaja == null && pr.Rol.Activo)
            .SelectMany(pr => pr.Rol.Familias).Select(rf => rf.FamiliaId).Distinct());
        var vistas = new HashSet<int>();
        var nombres = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (pendientes.TryDequeue(out var id))
        {
            if (!vistas.Add(id)) continue;
            var f = await db.Familias.Include(x => x.Patentes).ThenInclude(fp => fp.Patente).Include(x => x.FamiliasHijas)
                .FirstOrDefaultAsync(x => x.Id == id && x.Activo);
            if (f == null) continue;
            foreach (var fp in f.Patentes.Where(fp => fp.Patente.Activo)) nombres.Add(fp.Patente.Nombre);
            foreach (var h in f.FamiliasHijas.Where(h => h.Activo)) pendientes.Enqueue(h.Id);
        }
        return nombres;
    }

    [SegSqlFact]
    public async Task Catalogo_Final_UnicidadYRestriccionesRelacionales()
    {
        await using var e = Entorno.Crear();
        Assert.Equal(5, await e.Escalar<int>("SELECT COUNT(*) FROM Roles"));
        Assert.Equal(36, await e.Escalar<int>("SELECT COUNT(*) FROM Familias"));
        Assert.Equal(85, await e.Escalar<int>("SELECT COUNT(*) FROM Patentes"));
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Patentes WHERE Nombre IN ({string.Join(",", Retiradas.Select(r => "'" + r + "'"))})"));
        Assert.Equal(0, await e.Escalar<int>("SELECT COUNT(*) FROM Familias WHERE Nombre IN ('ALERTAS','ENTREGA')"));
        output.WriteLine($"Catálogo: roles=5 familias=36 patentes=85 familiaPatentes={await e.Escalar<int>("SELECT COUNT(*) FROM FamiliaPatentes")} rolFamilias={await e.Escalar<int>("SELECT COUNT(*) FROM RolFamilias")}");
        foreach (var (tabla, indice) in new[] { ("Roles", "IX_Roles_Nombre"), ("Familias", "IX_Familias_Nombre"), ("Patentes", "IX_Patentes_Nombre") })
            Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM sys.indexes WHERE name='{indice}' AND is_unique=1 AND object_id=OBJECT_ID('{tabla}')"));
        // Duplicado por mayúsculas/minúsculas rechazado por la base (la colación del esquema es insensible).
        var ex = await Assert.ThrowsAsync<SqlException>(() => e.Sql("INSERT Patentes (Nombre,Activo) VALUES (N'pago_registrar',1)"));
        Assert.Contains(ex.Number, new[] { 2601, 2627 });
        // Asociaciones duplicadas: la clave compuesta las impide.
        var fp = await e.Escalar<int>("SELECT TOP 1 FamiliaId FROM FamiliaPatentes");
        var pt = await e.Escalar<int>($"SELECT TOP 1 PatenteId FROM FamiliaPatentes WHERE FamiliaId={fp}");
        await Assert.ThrowsAsync<SqlException>(() => e.Sql($"INSERT FamiliaPatentes (FamiliaId,PatenteId) VALUES ({fp},{pt})"));
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Integridad_DetectaModificacionesDirectasEnTablasDePermisos()
    {
        await using var e = Entorno.Crear();
        Assert.Empty(await e.ErroresIntegridad());
        var fpFam = await e.Escalar<int>("SELECT TOP 1 FamiliaId FROM FamiliaPatentes ORDER BY FamiliaId,PatenteId");
        var fpPat = await e.Escalar<int>($"SELECT TOP 1 PatenteId FROM FamiliaPatentes WHERE FamiliaId={fpFam} ORDER BY PatenteId");
        var fpDvh = await e.Escalar<string>($"SELECT DVH FROM FamiliaPatentes WHERE FamiliaId={fpFam} AND PatenteId={fpPat}");

        // 1. Modificación de una patente (desactivarla).
        await e.Sql("UPDATE Patentes SET Activo=0 WHERE Nombre='PAGO_REGISTRAR'");
        Assert.Contains("Patentes:DVH_INVALIDO", await e.ErroresIntegridad());
        await e.Sql("UPDATE Patentes SET Activo=1 WHERE Nombre='PAGO_REGISTRAR'");
        Assert.Empty(await e.ErroresIntegridad());

        // 2. Modificación de la jerarquía de familias (cambio de padre).
        var hija = await e.Escalar<int>("SELECT TOP 1 Id FROM Familias WHERE FamiliaPadreId IS NOT NULL ORDER BY Id");
        var padre = await e.Escalar<int>($"SELECT FamiliaPadreId FROM Familias WHERE Id={hija}");
        await e.Sql($"UPDATE Familias SET FamiliaPadreId=NULL WHERE Id={hija}");
        Assert.Contains("Familias:DVH_INVALIDO", await e.ErroresIntegridad());
        await e.Sql($"UPDATE Familias SET FamiliaPadreId={padre} WHERE Id={hija}");
        Assert.Empty(await e.ErroresIntegridad());

        // 3. Baja directa de una asociación familia-patente (clave compuesta).
        await e.Sql($"DELETE FamiliaPatentes WHERE FamiliaId={fpFam} AND PatenteId={fpPat}");
        Assert.Contains("FamiliaPatentes:DVV_INVALIDO", await e.ErroresIntegridad());
        await e.Sql($"INSERT FamiliaPatentes (FamiliaId,PatenteId,DVH) VALUES ({fpFam},{fpPat},'{fpDvh}')");
        Assert.Empty(await e.ErroresIntegridad());

        // 4. Alta directa de una asociación rol-familia no autorizada (sin verificador).
        var rol = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='CLIENTE'");
        var ajena = await e.Escalar<int>($"SELECT TOP 1 f.Id FROM Familias f WHERE NOT EXISTS (SELECT 1 FROM RolFamilias rf WHERE rf.RolId={rol} AND rf.FamiliaId=f.Id) ORDER BY f.Id");
        await e.Sql($"INSERT RolFamilias (RolId,FamiliaId) VALUES ({rol},{ajena})");
        var errores = await e.ErroresIntegridad();
        Assert.Contains("RolFamilias:DVH_FALTANTE", errores);
        Assert.Contains("RolFamilias:DVV_INVALIDO", errores);
        await e.Sql($"DELETE RolFamilias WHERE RolId={rol} AND FamiliaId={ajena}");
        Assert.Empty(await e.ErroresIntegridad());

        // 5. Un guardado legítimo posterior sigue funcionando (el coordinador mantiene DVH/DVV).
        await using (var db = e.NuevoContexto())
        {
            var p = await db.Patentes.SingleAsync(x => x.Nombre == "PAGO_REGISTRAR");
            p.Descripcion = "descripcion de prueba";
            await db.SaveChangesAsync();
        }
        Assert.Empty(await e.ErroresIntegridad());
        await using (var db = e.NuevoContexto())
        {
            var p = await db.Patentes.SingleAsync(x => x.Nombre == "PAGO_REGISTRAR");
            p.Descripcion = null;
            await db.SaveChangesAsync();
        }
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Permisos_EquivalentesAlAlgoritmoAnterior_YMenosConsultas()
    {
        await using var e = Entorno.Crear();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var ids = new Dictionary<string, int>();
        foreach (var rol in new[] { "CAJA", "MECANICO", "STOCK" })
            ids[rol] = await e.CrearUsuario(rol, $"seg{rol.ToLower()}{sufijo}");

        const int Chequeos = 12;
        foreach (var (rol, id) in ids)
        {
            await using var dbAntes = e.NuevoContexto();
            var esperado = await PatentesLegadoAsync(dbAntes, id);

            // Conteo ANTES: el algoritmo anterior recalculaba todo en cada verificación.
            var antes = new Contador();
            await using var dbA = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(e.Cs).AddInterceptors(antes).Options);
            for (var i = 0; i < Chequeos; i++) await PatentesLegadoAsync(dbA, id);

            // Conteo DESPUÉS: PermisoService con memoización por petición (una instancia Scoped).
            var despues = new Contador();
            await using var dbD = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(e.Cs).AddInterceptors(despues).Options);
            var servicio = new PermisoService(dbD);
            foreach (var p in esperado.Take(Chequeos)) Assert.True(await servicio.TienePermisoAsync(id, p));
            for (var i = esperado.Count; i < Chequeos; i++) await servicio.TienePermisoAsync(id, "NO_EXISTE_" + i);
            Assert.False(await servicio.TienePermisoAsync(id, "ROL_CREAR"));
            var obtenidas = (await servicio.ObtenerPatentesAsync(id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Assert.True(esperado.SetEquals(obtenidas), $"Permisos efectivos distintos para {rol}");
            Assert.Equal(esperado.Count, (await servicio.ResolverParaVistaAsync(id)).Patentes.Count);
            output.WriteLine($"MEDICIÓN {rol}: permisos={esperado.Count}; consultas ANTES ({Chequeos} verificaciones)={antes.Consultas}; DESPUÉS ({Chequeos}+2 verificaciones)={despues.Consultas}");
            Assert.True(despues.Consultas < antes.Consultas);
        }

        // Revocación visible en la petición siguiente (nueva instancia) y no dentro de datos obsoletos de la misma tras guardar.
        var usuario = ids["STOCK"];
        await using (var db = e.NuevoContexto())
        {
            var servicio = new PermisoService(db);
            Assert.True(await servicio.TienePermisoAsync(usuario, "STOCK_MOVIMIENTO_VER"));
            var pr = await db.PersonaRoles.Include(x => x.Persona).ThenInclude(p => p.Usuario)
                .SingleAsync(x => x.Persona.Usuario!.Id == usuario);
            pr.FechaBaja = DateTime.Now;
            await db.SaveChangesAsync();   // el guardado invalida la memoria de esta instancia
            Assert.False(await servicio.TienePermisoAsync(usuario, "STOCK_MOVIMIENTO_VER"));
        }
        await using (var db = e.NuevoContexto())
            Assert.False(await new PermisoService(db).TienePermisoAsync(usuario, "STOCK_MOVIMIENTO_VER"));
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Seed_ActualizaDesdeCatalogoAnterior_RetiraPatentesYFamilias_SinOtorgarPermisos()
    {
        await using var e = Entorno.Crear();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var ids = new Dictionary<string, int>();
        foreach (var rol in new[] { "CAJA", "MECANICO", "STOCK" })
            ids[rol] = await e.CrearUsuario(rol, $"upg{rol.ToLower()}{sufijo}");

        // Reconstruye el estado de una versión anterior: patentes y familias hoy retiradas, con sus asociaciones.
        await using (var db = e.NuevoContexto())
        {
            Familia F(string n) => db.Familias.Single(f => f.Nombre == n);
            var alertas = new Familia { Nombre = "ALERTAS", Activo = true, FamiliaPadre = F("STOCK") };
            var entrega = new Familia { Nombre = "ENTREGA", Activo = true, FamiliaPadre = F("FACTURACION") };
            db.Familias.AddRange(alertas, entrega);
            Patente P(string n) => new() { Nombre = n, Activo = true };
            var pats = Retiradas.ToDictionary(n => n, P);
            db.Patentes.AddRange(pats.Values);
            void A(Familia f, string p) => db.FamiliaPatentes.Add(new FamiliaPatente { Familia = f, Patente = pats[p] });
            A(F("DIAGNOSTICOS"), "DIAGNOSTICO_FINALIZAR"); A(F("PRESUPUESTOS"), "PRESUPUESTO_APROBAR");
            A(F("PRESUPUESTOS"), "PRESUPUESTO_RECHAZAR"); A(alertas, "STOCK_ALERTAS"); A(entrega, "ENTREGA_REGISTRAR");
            await db.SaveChangesAsync();
        }
        Assert.Empty(await e.ErroresIntegridad());

        var antes = new Dictionary<string, HashSet<string>>();
        foreach (var (rol, id) in ids)
        {
            await using var db = e.NuevoContexto();
            antes[rol] = await PatentesLegadoAsync(db, id);
        }
        Assert.Contains("STOCK_ALERTAS", antes["STOCK"]);          // el estado anterior sí las otorgaba
        Assert.Contains("PRESUPUESTO_APROBAR", antes["MECANICO"]);

        var diagnostico = await Task.Run(() => { using var db = e.NuevoContexto(); return InicializadorBD.DiagnosticarCatalogo(db); });
        Assert.Contains(diagnostico, m => m.Contains("Patente obsoleta presente: STOCK_ALERTAS"));
        Assert.Contains(diagnostico, m => m.Contains("Familia obsoleta presente: ENTREGA"));

        await Task.Run(() =>
        {
            using var db = e.NuevoContexto();
            InicializadorBD.InicializarSeguridad(db);
            InicializadorBD.InicializarSeguridad(db);              // idempotente
        });

        foreach (var (rol, id) in ids)
        {
            await using var db = e.NuevoContexto();
            var despues = await PatentesLegadoAsync(db, id);
            Assert.True(despues.IsSubsetOf(antes[rol]), $"{rol}: no debe ganar permisos");
            Assert.True(despues.SetEquals(antes[rol].Except(Retiradas, StringComparer.OrdinalIgnoreCase)),
                $"{rol}: sólo pierde las patentes retiradas");
            output.WriteLine($"{rol}: {antes[rol].Count} -> {despues.Count} permisos; retiradas efectivas: {string.Join(",", antes[rol].Intersect(Retiradas))}");
        }
        Assert.Equal(36, await e.Escalar<int>("SELECT COUNT(*) FROM Familias"));
        Assert.Equal(85, await e.Escalar<int>("SELECT COUNT(*) FROM Patentes"));
        Assert.Equal(0, await e.Escalar<int>("SELECT COUNT(*) FROM Familias WHERE Nombre IN ('ALERTAS','ENTREGA')"));
        Assert.Empty(await e.ErroresIntegridad());
        await using (var db = e.NuevoContexto()) Assert.Empty(InicializadorBD.DiagnosticarCatalogo(db));
    }

    [SegSqlFact]
    public async Task Seed_BaseAnteriorACategoriasYCompras_CompletaFamiliasUnaVez_Idempotente_YConservaRevocaciones()
    {
        await using var e = Entorno.Crear();
        var stock = await e.CrearUsuario("STOCK", "scc" + Guid.NewGuid().ToString("N")[..8]);
        string[] familias = { "CATEGORIAS", "COMPRAS", "NEGOCIO" };
        // Reconstruye una base anterior: sin esas tres familias ni sus asociaciones (por EF, con DVH/DVV mantenidos).
        await using (var db = e.NuevoContexto())
        {
            var fs = await db.Familias.Where(f => familias.Contains(f.Nombre)).ToListAsync();
            db.FamiliaPatentes.RemoveRange(await db.FamiliaPatentes.Where(fp => familias.Contains(fp.Familia.Nombre)).ToListAsync());
            await db.SaveChangesAsync();
            db.Familias.RemoveRange(fs);
            await db.SaveChangesAsync();
        }
        await using (var db = e.NuevoContexto()) Assert.False(await new PermisoService(db).TienePermisoAsync(stock, "CATEGORIA_VER"));
        await Task.Run(() => { using var db = e.NuevoContexto(); InicializadorBD.InicializarSeguridad(db); InicializadorBD.InicializarSeguridad(db); });
        Assert.Equal(36, await e.Escalar<int>("SELECT COUNT(*) FROM Familias"));
        Assert.Equal(86, await e.Escalar<int>("SELECT COUNT(*) FROM FamiliaPatentes"));
        await using (var db = e.NuevoContexto())
        {
            var ps = new PermisoService(db);
            Assert.True(await ps.TienePermisoAsync(stock, "CATEGORIA_VER"));
            Assert.True(await ps.TienePermisoAsync(stock, "COMPRA_CONFIRMAR"));
            Assert.False(await ps.TienePermisoAsync(stock, "NEGOCIO_CONFIGURAR"));
        }
        // Una revocación posterior no se restaura (la familia ya existe: el alta única no se dispara).
        await using (var db = e.NuevoContexto())
        {
            db.FamiliaPatentes.Remove(await db.FamiliaPatentes.SingleAsync(fp => fp.Familia.Nombre == "COMPRAS" && fp.Patente.Nombre == "COMPRA_ANULAR"));
            await db.SaveChangesAsync();
        }
        await Task.Run(() => { using var db = e.NuevoContexto(); InicializadorBD.InicializarSeguridad(db); });
        Assert.Equal(85, await e.Escalar<int>("SELECT COUNT(*) FROM FamiliaPatentes"));
        // Se deja la base como estaba para las demás pruebas.
        await using (var db = e.NuevoContexto())
        {
            db.FamiliaPatentes.Add(new FamiliaPatente { FamiliaId = (await db.Familias.SingleAsync(f => f.Nombre == "COMPRAS")).Id, PatenteId = (await db.Patentes.SingleAsync(p => p.Nombre == "COMPRA_ANULAR")).Id });
            await db.SaveChangesAsync();
        }
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Seed_FamiliasFaltantes_SeCompletanPorSeparado_SinRestaurarRevocaciones()
    {
        await using var e = Entorno.Crear();
        // Estado parcial: CATEGORIAS existe pero con una asociación revocada; faltan COMPRAS y NEGOCIO.
        await using (var db = e.NuevoContexto())
        {
            var fs = await db.Familias.Where(f => f.Nombre == "COMPRAS" || f.Nombre == "NEGOCIO").ToListAsync();
            db.FamiliaPatentes.RemoveRange(await db.FamiliaPatentes.Where(fp => fp.Familia.Nombre == "COMPRAS" || fp.Familia.Nombre == "NEGOCIO" || (fp.Familia.Nombre == "CATEGORIAS" && fp.Patente.Nombre == "CATEGORIA_DESACTIVAR")).ToListAsync());
            await db.SaveChangesAsync();
            db.Familias.RemoveRange(fs);
            await db.SaveChangesAsync();
        }
        await Task.Run(() => { using var db = e.NuevoContexto(); InicializadorBD.InicializarSeguridad(db); InicializadorBD.InicializarSeguridad(db); });
        Assert.Equal(1, await e.Escalar<int>("SELECT COUNT(*) FROM Familias WHERE Nombre='COMPRAS'"));
        Assert.Equal(4, await e.Escalar<int>("SELECT COUNT(*) FROM FamiliaPatentes fp JOIN Familias f ON f.Id=fp.FamiliaId WHERE f.Nombre='COMPRAS'"));
        Assert.Equal(1, await e.Escalar<int>("SELECT COUNT(*) FROM FamiliaPatentes fp JOIN Familias f ON f.Id=fp.FamiliaId WHERE f.Nombre='NEGOCIO'"));
        Assert.Equal(0, await e.Escalar<int>("SELECT COUNT(*) FROM FamiliaPatentes fp JOIN Familias f ON f.Id=fp.FamiliaId JOIN Patentes p ON p.Id=fp.PatenteId WHERE f.Nombre='CATEGORIAS' AND p.Nombre='CATEGORIA_DESACTIVAR'")); // revocación conservada
        // Se restituye la asociación para dejar la base como estaba.
        await using (var db = e.NuevoContexto())
        {
            db.FamiliaPatentes.Add(new FamiliaPatente { FamiliaId = (await db.Familias.SingleAsync(f => f.Nombre == "CATEGORIAS")).Id, PatenteId = (await db.Patentes.SingleAsync(p => p.Nombre == "CATEGORIA_DESACTIVAR")).Id });
            await db.SaveChangesAsync();
        }
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Transicion_TablasDePermisos_EstableceLineaBaseSinLegitimarAlteraciones()
    {
        await using var e = Entorno.Crear();
        var baseDatos = new SqlConnectionStringBuilder(e.Cs).InitialCatalog;
        var backup = $@"C:\SQLData\Backup\{baseDatos}_transicion_{Guid.NewGuid():N}.bak";
        await e.Sql($"BACKUP DATABASE [{baseDatos}] TO DISK=N'{backup}' WITH CHECKSUM, INIT, FORMAT");

        // Estado equivalente a una base migrada: línea base de las 15 previas y las 4 nuevas sin verificadores.
        async Task LlevarAEstadoPrevio()
        {
            // La etapa de excepciones individuales (posterior) tampoco puede tener línea base: se vuelve a establecer al final.
            await e.Sql("DELETE PersonaPatentes; DELETE DigitosVerificadoresVerticales WHERE NombreEntidad IN ('Familias','Patentes','RolFamilias','FamiliaPatentes','PersonaPatentes')");
            await e.Sql("UPDATE Familias SET DVH=NULL; UPDATE Patentes SET DVH=NULL; UPDATE RolFamilias SET DVH=NULL; UPDATE FamiliaPatentes SET DVH=NULL;");
        }
        await LlevarAEstadoPrevio();
        var previo = await e.ErroresIntegridad();
        Assert.Contains("Familias:DVV_FALTANTE", previo);

        // Con una alteración previa en otra tabla protegida, la transición se rechaza y no escribe nada.
        await e.Sql("UPDATE Roles SET Activo=0 WHERE Nombre='STOCK'");
        await using (var db = e.NuevoContexto())
            await Assert.ThrowsAsync<IntegridadException>(() => new IntegridadService(db).TransicionarPermisosAsync(backup, true, true));
        await e.Sql("UPDATE Roles SET Activo=1 WHERE Nombre='STOCK'");
        Assert.Equal(0, await e.Escalar<int>("SELECT COUNT(*) FROM DigitosVerificadoresVerticales WHERE NombreEntidad IN ('Familias','Patentes','RolFamilias','FamiliaPatentes')"));

        // Sin confirmaciones explícitas no actúa.
        await using (var db = e.NuevoContexto())
            await Assert.ThrowsAsync<InvalidOperationException>(() => new IntegridadService(db).TransicionarPermisosAsync(backup, false, true));

        await using (var db = e.NuevoContexto())
            await new IntegridadService(db).TransicionarPermisosAsync(backup, true, true);
        Assert.Equal(new[] { "PersonaPatentes:DVV_FALTANTE" }, await e.ErroresIntegridad());   // sólo falta la etapa siguiente

        // No se repite ni se sobrescribe.
        await using (var db = e.NuevoContexto())
            await Assert.ThrowsAsync<InvalidOperationException>(() => new IntegridadService(db).TransicionarPermisosAsync(backup, true, true));
        Assert.Contains("PersonaPatentes:DVV_FALTANTE", await e.ErroresIntegridad());   // la etapa siguiente aún no tiene línea base

        // Etapa de excepciones individuales: se establece sobre la tabla vacía y no se repite.
        await using (var db = e.NuevoContexto())
            await new IntegridadService(db).TransicionarExcepcionesAsync(backup, true, true);
        Assert.Empty(await e.ErroresIntegridad());
        await using (var db = e.NuevoContexto())
            await Assert.ThrowsAsync<InvalidOperationException>(() => new IntegridadService(db).TransicionarExcepcionesAsync(backup, true, true));
        Assert.Equal(20, await e.Escalar<int>("SELECT COUNT(*) FROM DigitosVerificadoresVerticales"));
    }

    [SegSqlFact]
    public async Task EmailDeAcceso_CajaNoPuedeTransferirLaCuenta_AdminLoHaceConProcedimientoSeguro()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var caja = await e.CrearUsuario("CAJA", "cajaseg" + s);
        var admin = await e.CrearUsuario("ADMIN", "adminseg" + s);
        var cliente = await e.CrearUsuario("CLIENTE", "clienteseg" + s);
        var mecanico = await e.CrearUsuario("MECANICO", "mecseg" + s);
        async Task<(string Email, string Stamp)> Estado(int id)
        {
            await using var db = e.NuevoContexto();
            var u = await db.Usuarios.AsNoTracking().SingleAsync(x => x.Id == id);
            return (u.EmailLogin, u.SecurityStamp);
        }
        UsuarioEditViewModel Vm(int id, string user, string email) => new() { Id = id, Username = user, EmailLogin = email };

        // Negativo: CAJA intenta apropiarse de la cuenta de un cliente cambiando el destino de recuperación.
        var antes = await Estado(cliente);
        var r = await e.Usar(caja, sp => sp.GetRequiredService<UsuarioService>().EditarAsync(Vm(cliente, "clienteseg" + s, "atacante" + s + "@example.invalid"), caja));
        Assert.False(r.Exitoso);
        Assert.Equal(antes, await Estado(cliente));
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='USUARIO_EMAIL_CAMBIADO' AND EntidadId={cliente}"));

        // Positivo: CAJA conserva la corrección legítima de otros datos (usuario) sin tocar el email ni el stamp.
        r = await e.Usar(caja, sp => sp.GetRequiredService<UsuarioService>().EditarAsync(Vm(cliente, "clienteseg" + s + "x", antes.Email), caja));
        Assert.True(r.Exitoso);
        var trasRenombre = await Estado(cliente);
        Assert.Equal(antes, trasRenombre);

        // Negativo: ni siquiera un ADMIN cambia el email de acceso de un cliente desde esta pantalla.
        r = await e.Usar(admin, sp => sp.GetRequiredService<UsuarioService>().EditarAsync(Vm(cliente, "clienteseg" + s + "x", "otro" + s + "@example.invalid"), admin));
        Assert.False(r.Exitoso);
        Assert.Equal(antes, await Estado(cliente));

        // Negativo: CAJA no puede sobre personal interno.
        var antesMec = await Estado(mecanico);
        r = await e.Usar(caja, sp => sp.GetRequiredService<UsuarioService>().EditarAsync(Vm(mecanico, "mecseg" + s, "x" + s + "@example.invalid"), caja));
        Assert.False(r.Exitoso);
        Assert.Equal(antesMec, await Estado(mecanico));

        // Positivo: ADMIN cambia el email de una cuenta interna con rotación de stamp, auditoría y aviso al titular anterior.
        e.Correo.Destinos.Clear();
        var nuevo = "nuevo" + s + "@example.invalid";
        r = await e.Usar(admin, sp => sp.GetRequiredService<UsuarioService>().EditarAsync(Vm(mecanico, "mecseg" + s, nuevo), admin));
        Assert.True(r.Exitoso);
        var despues = await Estado(mecanico);
        Assert.Equal(nuevo, despues.Email);
        Assert.NotEqual(antesMec.Stamp, despues.Stamp);
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='USUARIO_EMAIL_CAMBIADO' AND EntidadId={mecanico}"));
        Assert.Contains(antesMec.Email, e.Correo.Destinos);
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task CrearUsuario_EnviaCredencialesFueraDeLaTransaccion_YRevierteSiFallaElEnvio()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.CrearUsuario("ADMIN", "admcrear" + s);
        async Task<int> PersonaSinCuenta(string nombre)
        {
            await using var db = e.NuevoContexto();
            var p = new Persona { Nombre = nombre, Apellido = "Alta", Dni = "7" + Random.Shared.NextInt64(10_000_000, 99_999_999), Telefono = "1100000000", Email = nombre + "@example.invalid", Activo = true };
            p.Roles.Add(new PersonaRol { Rol = await db.Roles.SingleAsync(r => r.Nombre == "MECANICO"), FechaAlta = DateTime.Now });
            db.Personas.Add(p); await db.SaveChangesAsync(); return p.Id;
        }

        // Éxito: el correo sale con la transacción ya cerrada.
        var ok = await PersonaSinCuenta("ok" + s);
        e.Correo.Destinos.Clear(); e.Correo.HuboTransaccionAbierta = false; e.Correo.Falla = false;
        var r = await e.Usar(admin, sp =>
        {
            var ctx = sp.GetRequiredService<MecaniCarContext>();
            e.Correo.TransaccionAbierta = () => ctx.Database.CurrentTransaction != null;
            return sp.GetRequiredService<UsuarioService>().CrearAsync(new UsuarioCreateViewModel { PersonaId = ok, Username = "ok" + s, EmailLogin = $"ok{s}@example.invalid" }, admin);
        });
        Assert.True(r.Exitoso, r.Mensaje);
        Assert.False(e.Correo.HuboTransaccionAbierta);
        Assert.Contains($"ok{s}@example.invalid", e.Correo.Destinos);
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Usuarios WHERE PersonaId={ok}"));

        // Fallo SMTP: la cuenta no queda huérfana, se audita la reversión y se puede reintentar.
        var fallo = await PersonaSinCuenta("fallo" + s);
        var revertidasAntes = await e.Escalar<int>("SELECT COUNT(*) FROM Auditorias WHERE Accion='USUARIO_ALTA_REVERTIDA'");
        e.Correo.Falla = true;
        r = await e.Usar(admin, sp =>
        {
            var ctx = sp.GetRequiredService<MecaniCarContext>();
            e.Correo.TransaccionAbierta = () => ctx.Database.CurrentTransaction != null;
            return sp.GetRequiredService<UsuarioService>().CrearAsync(new UsuarioCreateViewModel { PersonaId = fallo, Username = "fa" + s, EmailLogin = $"fa{s}@example.invalid" }, admin);
        });
        Assert.False(r.Exitoso);
        Assert.False(e.Correo.HuboTransaccionAbierta);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Usuarios WHERE PersonaId={fallo}"));
        Assert.Equal(revertidasAntes + 1, await e.Escalar<int>("SELECT COUNT(*) FROM Auditorias WHERE Accion='USUARIO_ALTA_REVERTIDA'"));

        e.Correo.Falla = false; e.Correo.TransaccionAbierta = null;   // el contexto del intento anterior ya fue liberado
        r = await e.Usar(admin, sp => sp.GetRequiredService<UsuarioService>().CrearAsync(
            new UsuarioCreateViewModel { PersonaId = fallo, Username = "fa" + s, EmailLogin = $"fa{s}@example.invalid" }, admin));
        Assert.True(r.Exitoso, r.Mensaje);
        Assert.Empty(await e.ErroresIntegridad());
    }

    // ---- SEG-04: bloqueo temporal por intentos fallidos ----
    private static async Task<LoginResult> Intentar(Entorno e, string usuario, string clave) =>
        await e.Usar(1, sp => sp.GetRequiredService<AccountService>().LoginAsync(usuario, clave));

    [SegSqlFact]
    public async Task Bloqueo_CincoFallos_BloqueaSinExtenderseNiEnumerar_YLaClaveCorrectaNoLoSalta()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var id = await e.CrearUsuario("CAJA", "bq" + s, clave: "Correcta!9aA" + s);
        var stamp = await e.Escalar<string>($"SELECT SecurityStamp FROM Usuarios WHERE Id={id}");
        for (var i = 1; i <= 4; i++)
        {
            var r = await Intentar(e, "bq" + s, "mala" + i);
            Assert.False(r.Exitoso);
            Assert.Equal(i, await e.Escalar<int>($"SELECT Fallidos FROM IntentosAcceso WHERE UsuarioId={id}"));
            Assert.Null(await e.Escalar<string>($"SELECT CONVERT(varchar(40),BloqueadoHastaUtc) FROM IntentosAcceso WHERE UsuarioId={id}"));
        }
        var quinto = await Intentar(e, "bq" + s, "mala5");
        Assert.False(quinto.Exitoso);
        var hasta = await e.Escalar<DateTime>($"SELECT BloqueadoHastaUtc FROM IntentosAcceso WHERE UsuarioId={id}");
        Assert.InRange((hasta - DateTime.UtcNow).TotalMinutes, 14, 15.1);
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='CUENTA_BLOQUEADA' AND EntidadId={id}"));

        // Bloqueada: la contraseña correcta tampoco entra, el mensaje es idéntico al de una credencial incorrecta o inexistente y no se extiende.
        var conClave = await Intentar(e, "bq" + s, "Correcta!9aA" + s);
        var inexistente = await Intentar(e, "noexiste" + s, "x");
        Assert.False(conClave.Exitoso);
        Assert.Equal(inexistente.Mensaje, conClave.Mensaje);
        Assert.Equal(quinto.Mensaje, conClave.Mensaje);
        await Intentar(e, "bq" + s, "mala6");
        Assert.Equal(hasta, await e.Escalar<DateTime>($"SELECT BloqueadoHastaUtc FROM IntentosAcceso WHERE UsuarioId={id}"));
        Assert.Equal(5, await e.Escalar<int>($"SELECT Fallidos FROM IntentosAcceso WHERE UsuarioId={id}"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='CUENTA_BLOQUEADA' AND EntidadId={id}"));
        // Sesiones existentes: el bloqueo no rota el SecurityStamp (no expulsa a quien ya tiene sesión).
        Assert.Equal(stamp, await e.Escalar<string>($"SELECT SecurityStamp FROM Usuarios WHERE Id={id}"));
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM IntentosAcceso WHERE UsuarioId NOT IN (SELECT Id FROM Usuarios)"));
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Bloqueo_ExitoReiniciaElContador_YElVencimientoDesbloqueaAutomaticamente()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var id = await e.CrearUsuario("STOCK", "bx" + s, clave: "Correcta!9aA" + s);
        for (var i = 0; i < 4; i++) await Intentar(e, "bx" + s, "mala");
        Assert.True((await Intentar(e, "bx" + s, "Correcta!9aA" + s)).Exitoso);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM IntentosAcceso WHERE UsuarioId={id}"));
        for (var i = 0; i < 4; i++) await Intentar(e, "bx" + s, "mala");
        Assert.Equal(4, await e.Escalar<int>($"SELECT Fallidos FROM IntentosAcceso WHERE UsuarioId={id}"));   // consecutivos: no 8

        await Intentar(e, "bx" + s, "mala");                                       // quinto: bloquea
        Assert.False((await Intentar(e, "bx" + s, "Correcta!9aA" + s)).Exitoso);
        await e.Sql($"UPDATE IntentosAcceso SET BloqueadoHastaUtc = DATEADD(MINUTE,-1,SYSUTCDATETIME()) WHERE UsuarioId={id}");   // vence el plazo
        Assert.True((await Intentar(e, "bx" + s, "Correcta!9aA" + s)).Exitoso);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM IntentosAcceso WHERE UsuarioId={id}"));

        // Tras vencer, un fallo reinicia el conteo en 1 y deja constancia del desbloqueo.
        for (var i = 0; i < 5; i++) await Intentar(e, "bx" + s, "mala");
        await e.Sql($"UPDATE IntentosAcceso SET BloqueadoHastaUtc = DATEADD(MINUTE,-1,SYSUTCDATETIME()) WHERE UsuarioId={id}");
        await Intentar(e, "bx" + s, "mala");
        Assert.Equal(1, await e.Escalar<int>($"SELECT Fallidos FROM IntentosAcceso WHERE UsuarioId={id}"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='CUENTA_DESBLOQUEADA' AND EntidadId={id}"));
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Bloqueo_IntentosConcurrentes_UnSoloBloqueo_YNoContabilizaInexistentesNiInactivos()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var id = await e.CrearUsuario("MECANICO", "bc" + s, clave: "Correcta!9aA" + s);
        await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(() => Intentar(e, "bc" + s, "mala"))));
        Assert.Equal(5, await e.Escalar<int>($"SELECT Fallidos FROM IntentosAcceso WHERE UsuarioId={id}"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='CUENTA_BLOQUEADA' AND EntidadId={id}"));

        var inactivo = await e.CrearUsuario("CAJA", "bi" + s, clave: "Correcta!9aA" + s);
        await using (var db = e.NuevoContexto()) { (await db.Usuarios.SingleAsync(u => u.Id == inactivo)).Activo = false; await db.SaveChangesAsync(); }   // por EF: conserva DVH/DVV
        for (var i = 0; i < 6; i++) await Intentar(e, "bi" + s, "mala");
        await Intentar(e, "fantasma" + s, "mala");
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM IntentosAcceso WHERE UsuarioId={inactivo}"));
    }

    // ---- Cambio de correo de acceso de CLIENTE (autoservicio con verificación del nuevo correo) ----
    private static string TokenDeCorreo(string? cuerpo) =>
        System.Text.RegularExpressions.Regex.Match(cuerpo ?? "", "#([A-Za-z0-9_-]{43})").Groups[1].Value;

    private static async Task<int> ClienteHabilitado(Entorno e, string prefijo, string clave)
    {
        var id = await e.CrearUsuario("CLIENTE", prefijo, clave: clave);
        await using var db = e.NuevoContexto();
        var u = await db.Usuarios.Include(x => x.Persona).SingleAsync(x => x.Id == id);
        u.Persona.Dni = "3" + Random.Shared.Next(1_000_000, 9_999_999); u.Persona.Telefono = "1155550000";
        db.InvitacionesCliente.Add(new InvitacionCliente { PersonaId = u.PersonaId, EmailDestino = u.EmailLogin, TokenHash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            FechaCreacion = DateTime.UtcNow.AddHours(-2), FechaExpiracion = DateTime.UtcNow.AddHours(1), FechaConsumida = DateTime.UtcNow.AddHours(-1) });
        await db.SaveChangesAsync();
        return id;
    }

    [SegSqlFact]
    public async Task CambioEmailCliente_ReautenticacionTokenUnicoRotacionYAvisoAlCorreoAnterior()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var clave = "Correcta!9aA" + s;
        var id = await ClienteHabilitado(e, "ce" + s, clave);
        var otro = await ClienteHabilitado(e, "co" + s, "Otra!9aAx" + s);
        var anterior = $"ce{s}@example.invalid"; var nuevo = $"nuevo{s}@example.invalid";
        Task<ServiceResult> Pedir(string email, string pass) => e.Usar(id, sp => sp.GetRequiredService<SeguridadClienteService>().SolicitarCambioEmailAsync(new() { NuevoEmail = email, PasswordActual = pass }, id));
        Task<ServiceResult> Confirmar(string t) => e.Usar(0, sp => sp.GetRequiredService<SeguridadClienteService>().ConfirmarCambioEmailAsync(t));
        var stamp = await e.Escalar<string>($"SELECT SecurityStamp FROM Usuarios WHERE Id={id}");

        // Contraseña incorrecta: rechazo neutro, sin correo ni solicitud, y cuenta para el bloqueo temporal.
        var r = await Pedir(nuevo, "incorrecta");
        Assert.False(r.Exitoso); Assert.Equal(SeguridadClienteService.IdentidadNoVerificada, r.Mensaje);
        Assert.Empty(e.Correo.Destinos);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM CambiosEmailCliente WHERE UsuarioId={id}"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT Fallidos FROM IntentosAcceso WHERE UsuarioId={id}"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='CLIENTE_EMAIL_RECHAZADO' AND EntidadId={id}"));

        // Correo de otra cuenta: respuesta idéntica a la exitosa y no se envía nada.
        var neutra = await Pedir($"co{s}@example.invalid", clave);
        Assert.True(neutra.Exitoso); Assert.Equal(SeguridadClienteService.RespuestaCambioEmail, neutra.Mensaje);
        Assert.Empty(e.Correo.Destinos);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM CambiosEmailCliente WHERE UsuarioId={id}"));

        // Solicitud válida: enlace sólo al NUEVO correo; el de acceso, la sesión (SecurityStamp) y la habilitación no cambian todavía.
        var ok = await Pedir(nuevo, clave);
        Assert.True(ok.Exitoso); Assert.Equal(SeguridadClienteService.RespuestaCambioEmail, ok.Mensaje);
        Assert.Equal(new[] { nuevo }, e.Correo.Destinos.ToArray());
        var token = TokenDeCorreo(e.Correo.Cuerpo); Assert.Equal(43, token.Length);
        Assert.Equal(anterior, await e.Escalar<string>($"SELECT EmailLogin FROM Usuarios WHERE Id={id}"));
        Assert.Equal(stamp, await e.Escalar<string>($"SELECT SecurityStamp FROM Usuarios WHERE Id={id}"));
        Assert.DoesNotContain(token, await e.Escalar<string>($"SELECT TokenHash FROM CambiosEmailCliente WHERE UsuarioId={id}"));   // sólo se guarda el hash
        Assert.True(await e.Usar(id, sp => sp.GetRequiredService<SeguridadClienteService>().PuedeGestionarAsync(id)));

        // Enfriamiento: una segunda solicitud inmediata no envía otro correo.
        await Pedir(nuevo, clave);
        Assert.Single(e.Correo.Destinos);

        // Confirmación concurrente: exactamente una gana (token de un solo uso).
        var resultados = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => Confirmar(token))));
        Assert.Equal(1, resultados.Count(x => x.Exitoso));
        Assert.Equal(nuevo, await e.Escalar<string>($"SELECT EmailLogin FROM Usuarios WHERE Id={id}"));
        Assert.NotEqual(stamp, await e.Escalar<string>($"SELECT SecurityStamp FROM Usuarios WHERE Id={id}"));
        Assert.Contains(anterior, e.Correo.Destinos);                      // aviso al correo anterior
        Assert.False((await Confirmar(token)).Exitoso);                     // reutilización rechazada
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='CLIENTE_EMAIL_CONFIRMADO' AND EntidadId={id}"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='CLIENTE_EMAIL_SOLICITADO' AND EntidadId={id}"));
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Descripcion LIKE '%@example.invalid%' AND Accion LIKE 'CLIENTE_EMAIL_%'"));   // sin correos en la traza

        // La cuenta sigue habilitada con el nuevo correo; inicia sesión con él y ya no con el anterior.
        Assert.True(await e.Usar(id, sp => sp.GetRequiredService<SeguridadClienteService>().PuedeGestionarAsync(id)));
        Assert.True((await Intentar(e, nuevo, clave)).Exitoso);
        Assert.False((await Intentar(e, anterior, clave)).Exitoso);
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Bloqueo_RecuperacionDePasswordConEnlaceValido_LevantaElBloqueoYRotaLaSesion()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var vieja = "Correcta!9aA" + s; var nueva = "NuevaClave!7zQ" + s;
        var id = await ClienteHabilitado(e, "rc" + s, vieja);
        var correo = $"rc{s}@example.invalid";
        var stamp = await e.Escalar<string>($"SELECT SecurityStamp FROM Usuarios WHERE Id={id}");

        // Cinco fallos: la cuenta queda bloqueada y ni la contraseña correcta entra.
        for (var i = 0; i < 5; i++) Assert.False((await Intentar(e, "rc" + s, "mala" + i)).Exitoso);
        Assert.NotNull(await e.Escalar<string>($"SELECT CONVERT(varchar(40),BloqueadoHastaUtc) FROM IntentosAcceso WHERE UsuarioId={id}"));
        Assert.False((await Intentar(e, "rc" + s, vieja)).Exitoso);

        // Recuperación pública (respuesta neutra) estando bloqueada: el enlace va sólo al correo de la cuenta.
        e.Correo.Destinos.Clear();
        await e.Usar(0, async sp => { await sp.GetRequiredService<SeguridadClienteService>().SolicitarRecuperacionAsync(correo); return true; });
        Assert.Equal(new[] { correo }, e.Correo.Destinos.ToArray());
        var token = TokenDeCorreo(e.Correo.Cuerpo); Assert.Equal(43, token.Length);
        Assert.True(await e.Usar(0, sp => sp.GetRequiredService<SeguridadClienteService>().ValidarEnlaceAsync(token)));
        Assert.DoesNotContain(token, await e.Escalar<string>($"SELECT TokenHash FROM EnlacesPasswordCliente WHERE UsuarioId={id}"));

        // Un token inválido no levanta nada.
        var falso = new string('A', 43);
        Assert.False((await e.Usar(0, sp => sp.GetRequiredService<SeguridadClienteService>().RestablecerAsync(
            new() { Token = falso, Password = nueva, ConfirmarPassword = nueva }))).Exitoso);
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM IntentosAcceso WHERE UsuarioId={id}"));

        Task<ServiceResult> Restablecer(string clave) => e.Usar(0, sp => sp.GetRequiredService<SeguridadClienteService>().RestablecerAsync(
            new() { Token = token, Password = clave, ConfirmarPassword = clave }));
        var r = await Restablecer(nueva);
        Assert.True(r.Exitoso, r.Mensaje);

        // Contador y bloqueo restablecidos, con constancia; el SecurityStamp rota (se cierran las sesiones previas).
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM IntentosAcceso WHERE UsuarioId={id}"));
        Assert.NotEqual(stamp, await e.Escalar<string>($"SELECT SecurityStamp FROM Usuarios WHERE Id={id}"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='PASSWORD_CLIENTE_RESTABLECIDA' AND EntidadId={id}"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='CUENTA_DESBLOQUEADA' AND EntidadId={id}"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='CUENTA_BLOQUEADA' AND EntidadId={id}"));

        // Nueva contraseña entra; la anterior se rechaza; el enlace no se reutiliza ni como validación.
        Assert.True((await Intentar(e, "rc" + s, nueva)).Exitoso);
        Assert.False((await Intentar(e, "rc" + s, vieja)).Exitoso);
        Assert.False((await Restablecer("OtraClave!5kP" + s)).Exitoso);
        Assert.False(await e.Usar(0, sp => sp.GetRequiredService<SeguridadClienteService>().ValidarEnlaceAsync(token)));
        Assert.True((await Intentar(e, "rc" + s, nueva)).Exitoso);   // la reutilización fallida no cambió la clave
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task CambioEmailCliente_VencimientoCambioDeEstadoYCorreoTomadoInvalidanLaSolicitud()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var clave = "Correcta!9aA" + s;
        var id = await ClienteHabilitado(e, "cv" + s, clave);
        Task<ServiceResult> Pedir(string email) => e.Usar(id, sp => sp.GetRequiredService<SeguridadClienteService>().SolicitarCambioEmailAsync(new() { NuevoEmail = email, PasswordActual = clave }, id));
        Task<ServiceResult> Confirmar(string t) => e.Usar(0, sp => sp.GetRequiredService<SeguridadClienteService>().ConfirmarCambioEmailAsync(t));
        async Task Reenfriar() => await e.Sql($"UPDATE CambiosEmailCliente SET FechaCreacion=DATEADD(MINUTE,-5,FechaCreacion), FechaExpiracion=DATEADD(MINUTE,-5,FechaExpiracion) WHERE UsuarioId={id}");

        // Vencido.
        await Pedir($"v1{s}@example.invalid"); var t1 = TokenDeCorreo(e.Correo.Cuerpo);
        await e.Sql($"UPDATE CambiosEmailCliente SET FechaCreacion=DATEADD(MINUTE,-40,FechaCreacion), FechaExpiracion=DATEADD(MINUTE,-40,FechaExpiracion) WHERE UsuarioId={id}");
        Assert.False((await Confirmar(t1)).Exitoso);

        // Una solicitud nueva invalida el enlace anterior (sólo uno vigente).
        await Pedir($"v2{s}@example.invalid"); var t2 = TokenDeCorreo(e.Correo.Cuerpo);
        await Reenfriar(); await Pedir($"v3{s}@example.invalid"); var t3 = TokenDeCorreo(e.Correo.Cuerpo);
        Assert.NotEqual(t2, t3);
        Assert.False((await Confirmar(t2)).Exitoso);

        // Cambio de estado de la cuenta (rotación del SecurityStamp, p. ej. nueva contraseña) invalida la solicitud pendiente.
        await using (var db = e.NuevoContexto()) { (await db.Usuarios.SingleAsync(u => u.Id == id)).SecurityStamp = Guid.NewGuid().ToString("N"); await db.SaveChangesAsync(); }
        Assert.False((await Confirmar(t3)).Exitoso);
        Assert.Equal($"cv{s}@example.invalid", await e.Escalar<string>($"SELECT EmailLogin FROM Usuarios WHERE Id={id}"));

        // El correo es tomado por otra cuenta antes de confirmar: se rechaza, se audita y la solicitud queda invalidada.
        await Reenfriar(); await Pedir($"v4{s}@example.invalid"); var t4 = TokenDeCorreo(e.Correo.Cuerpo);
        await ClienteHabilitado(e, "vt" + s, "Otra!9aAx" + s);
        await using (var db = e.NuevoContexto()) { (await db.Usuarios.SingleAsync(u => u.Username == "vt" + s)).EmailLogin = $"v4{s}@example.invalid"; await db.SaveChangesAsync(); }
        Assert.False((await Confirmar(t4)).Exitoso);
        Assert.Equal($"cv{s}@example.invalid", await e.Escalar<string>($"SELECT EmailLogin FROM Usuarios WHERE Id={id}"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='CLIENTE_EMAIL_RECHAZADO' AND Resultado='Rechazado' AND EntidadId={id}"));
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Autorizacion_DeclaradaCoincideConCatalogo_YBypassAdminNoOcultaInconsistencias()
    {
        await using var e = Entorno.Crear();
        // 1. Toda patente declarada en [Permiso] existe y está activa en el catálogo (no hay verificaciones huérfanas).
        var campo = typeof(MecaniCar360.Attributes.PermisoAttribute).GetField("_patentes",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var declaradas = typeof(MecaniCar360.Attributes.PermisoAttribute).Assembly.GetTypes()
            .Where(t => typeof(Microsoft.AspNetCore.Mvc.ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => new[] { (System.Reflection.MemberInfo)t }.Concat(t.GetMethods()))
            .SelectMany(m => m.GetCustomAttributes(typeof(MecaniCar360.Attributes.PermisoAttribute), false))
            .SelectMany(a => (string[])campo.GetValue(a)!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        await using var db = e.NuevoContexto();
        var activas = (await db.Patentes.AsNoTracking().Where(p => p.Activo).Select(p => p.Nombre).ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.All(declaradas, d => Assert.Contains(d, activas));
        Assert.All(Retiradas, r => Assert.DoesNotContain(r, declaradas));
        output.WriteLine($"Patentes declaradas en controladores: {declaradas.Count}; activas en catálogo: {activas.Count}");

        // 2. Operaciones reservadas de hecho a ADMIN (ningún rol no-ADMIN las obtiene por familias): conjunto explícito y revisado.
        var soloAdmin = await db.Database.SqlQueryRaw<string>(@"
            WITH r AS (
              SELECT f.Id FROM RolFamilias rf JOIN Roles ro ON ro.Id=rf.RolId JOIN Familias f ON f.Id=rf.FamiliaId
              WHERE ro.Nombre<>'ADMIN' AND f.Activo=1
              UNION ALL SELECT h.Id FROM Familias h JOIN r ON h.FamiliaPadreId=r.Id WHERE h.Activo=1)
            SELECT p.Nombre AS Value FROM Patentes p WHERE p.Activo=1 AND p.Id NOT IN
              (SELECT fp.PatenteId FROM r JOIN FamiliaPatentes fp ON fp.FamiliaId=r.Id)").ToListAsync();
        var esperadas = new[] { "AUDITORIA_VER", "DASHBOARD_VER", "FACTURA_ANULAR", "GARANTIA_ANULAR", "NEGOCIO_CONFIGURAR",
            "ORDEN_ASIGNAR_MECANICO", "REPORTES_VER", "ROL_CREAR", "ROL_DESACTIVAR", "ROL_MODIFICAR", "ROL_VER", "SEGURIDAD_ADMINISTRAR", "USUARIO_PERMISOS_ADMINISTRAR" };
        output.WriteLine("Sólo ADMIN: " + string.Join(", ", soloAdmin.OrderBy(x => x)));
        Assert.Equal(esperadas.OrderBy(x => x), soloAdmin.OrderBy(x => x));

        // 3. El bypass no oculta carencias: un usuario CAJA no obtiene lo reservado a ADMIN (en particular no asigna mecánicos).
        var caja = await e.CrearUsuario("CAJA", "bypass" + Guid.NewGuid().ToString("N")[..8]);
        await using var db2 = e.NuevoContexto();
        var permisos = new PermisoService(db2);
        foreach (var reservada in esperadas) Assert.False(await permisos.TienePermisoAsync(caja, reservada), reservada);
        Assert.False(await permisos.EsAdministradorAsync(caja));
    }

    [SegSqlFact]
    public async Task AltaPersonal_EnviaFueraDeTransaccion_YCompensaSiFallaElEnvio()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.CrearUsuario("ADMIN", "admalta" + s);
        int rolMec = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='MECANICO'");
        NuevoPersonalViewModel Vm(string n) => new() { Nombre = n, Apellido = "Alta", Dni = "6" + Random.Shared.NextInt64(1_000_000, 9_999_999), Telefono = "1100000000",
            Email = n + "@example.invalid", Username = n, EmailLogin = n + "@example.invalid", RolId = rolMec };
        Task<MecaniCar360.Models.DTOs.ServiceResult> Alta(NuevoPersonalViewModel vm) => e.Usar(admin, sp =>
        {
            var ctx = sp.GetRequiredService<MecaniCarContext>();
            e.Correo.TransaccionAbierta = () => ctx.Database.CurrentTransaction != null;
            return sp.GetRequiredService<AltaPersonalService>().CrearAsync(vm, admin);
        });
        e.Correo.Falla = false; e.Correo.HuboTransaccionAbierta = false;
        var ok = Vm("ok" + s);
        var r = await Alta(ok);
        Assert.True(r.Exitoso, r.Mensaje);
        Assert.False(e.Correo.HuboTransaccionAbierta);
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Usuarios WHERE Username='{ok.Username}'"));

        var malo = Vm("fa" + s); e.Correo.Falla = true;
        r = await Alta(malo);
        Assert.False(r.Exitoso);
        Assert.False(e.Correo.HuboTransaccionAbierta);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Usuarios WHERE Username='{malo.Username}'"));
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Personas WHERE Email='{malo.Email}'"));
        e.Correo.Falla = false; e.Correo.TransaccionAbierta = null;
        r = await Alta(malo);                                  // reintento posible con los mismos datos
        Assert.True(r.Exitoso, r.Mensaje);
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task AltaPersonal_NoAdmiteRolCliente_UnSoloRolInterno_YAuditaElAlta()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.CrearUsuario("ADMIN", "admaex" + s);
        int rolCliente = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='CLIENTE'");
        int rolCaja = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='CAJA'");
        NuevoPersonalViewModel Vm(string n, int rol) => new() { Nombre = n, Apellido = "Alta", Dni = "7" + Random.Shared.NextInt64(1_000_000, 9_999_999), Telefono = "1100000000",
            Email = n + "@example.invalid", Username = n, EmailLogin = n + "@example.invalid", RolId = rol };
        Task<MecaniCar360.Models.DTOs.ServiceResult> Alta(NuevoPersonalViewModel vm) => e.Usar(admin, sp => sp.GetRequiredService<AltaPersonalService>().CrearAsync(vm, admin));
        e.Correo.Falla = false;
        var cli = Vm("cl" + s, rolCliente);
        Assert.False((await Alta(cli)).Exitoso);                     // CLIENTE no es un rol interno
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Usuarios WHERE Username='{cli.Username}'"));
        var ok = Vm("cj" + s, rolCaja);
        var r = await Alta(ok);
        Assert.True(r.Exitoso, r.Mensaje);
        var persona = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Username='{ok.Username}'");
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaRoles WHERE PersonaId={persona}"));
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaRoles pr JOIN Roles r ON r.Id=pr.RolId WHERE pr.PersonaId={persona} AND r.Nombre='CLIENTE'"));
        Assert.Equal(3, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion IN ('PERSONA_CREADA','ROL_ASIGNADO','USUARIO_CREADO') AND UsuarioId={admin} AND ((Entidad='Persona' AND EntidadId={persona}) OR (Entidad='Usuario' AND EntidadId=(SELECT Id FROM Usuarios WHERE Username='{ok.Username}')))"));
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Roles_AsignarQuitar_PermisosSeRevocan_StampRota_UltimoAdminProtegido_Auditoria()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.CrearUsuario("ADMIN", "admroles" + s);
        var mec = await e.CrearUsuario("MECANICO", "mecroles" + s);
        var personaMec = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={mec}");
        int Rol(string n) => e.Escalar<int>($"SELECT Id FROM Roles WHERE Nombre='{n}'").Result;
        var stampAntes = await e.Escalar<string>($"SELECT SecurityStamp FROM Usuarios WHERE Id={mec}");

        // Asignar CAJA al mecánico: gana permisos de CAJA; duplicado rechazado.
        var r = await e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().AsignarRolAsync(personaMec, Rol("CAJA"), admin));
        Assert.True(r.Exitoso, r.Mensaje);
        Assert.False((await e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().AsignarRolAsync(personaMec, Rol("CAJA"), admin))).Exitoso);
        await using (var db = e.NuevoContexto()) Assert.True(await new PermisoService(db).TienePermisoAsync(mec, "FACTURA_VER"));

        // Quitar CAJA: permiso revocado en la petición siguiente y sesiones invalidadas (stamp rotado).
        r = await e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().QuitarRolAsync(personaMec, Rol("CAJA"), admin));
        Assert.True(r.Exitoso, r.Mensaje);
        await using (var db = e.NuevoContexto()) Assert.False(await new PermisoService(db).TienePermisoAsync(mec, "FACTURA_VER"));
        Assert.NotEqual(stampAntes, await e.Escalar<string>($"SELECT SecurityStamp FROM Usuarios WHERE Id={mec}"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='ROL_QUITADO' AND EntidadId={personaMec}"));

        // Un usuario sin ROL_MODIFICAR/ADMIN no puede escalar privilegios.
        var intento = await e.Usar(mec, sp => sp.GetRequiredService<PersonaService>().AsignarRolAsync(personaMec, Rol("ADMIN"), mec));
        Assert.False(intento.Exitoso);
        await using (var db = e.NuevoContexto()) Assert.False(await new PermisoService(db).EsAdministradorAsync(mec));

        // CLIENTE no es administrable desde aquí; no se puede quitar el último ADMIN efectivo ni el propio.
        Assert.False((await e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().AsignarRolAsync(personaMec, Rol("CLIENTE"), admin))).Exitoso);
        var personaAdmin = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={admin}");
        Assert.False((await e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().QuitarRolAsync(personaAdmin, Rol("ADMIN"), admin))).Exitoso);

        // Deshabilitar al mecánico: sin permisos efectivos.
        r = await e.Usar(admin, sp => sp.GetRequiredService<UsuarioService>().CambiarEstadoAsync(mec, admin));
        Assert.True(r.Exitoso, r.Mensaje);
        await using (var db = e.NuevoContexto()) Assert.False(await new PermisoService(db).TienePermisoAsync(mec, "PAGO_REGISTRAR"));
        Assert.Empty(await e.ErroresIntegridad());

        // Consulta de solo lectura: ADMIN sí; CAJA no.
        var caja = await e.CrearUsuario("CAJA", "cajaq" + s);
        var q = await e.Usar(admin, sp => sp.GetRequiredService<ConsultaPermisosService>().ConsultarAsync(admin, personaMec));
        Assert.True(q.Exitoso);
        Assert.Equal(5, q.Data!.Roles.Count);
        Assert.Equal(85, q.Data.Roles.Single(x => x.Rol == "ADMIN").Patentes.Count);
        Assert.Equal(28, q.Data.Roles.Single(x => x.Rol == "CAJA").Patentes.Count);
        Assert.False((await e.Usar(caja, sp => sp.GetRequiredService<ConsultaPermisosService>().ConsultarAsync(caja, null))).Exitoso);
    }

    [SegSqlFact]
    public async Task ConsultaPermisos_Admin_FamiliasDelRolYAccesoTotalSoloConPersonaYCuentaActivas()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var consultor = await e.CrearUsuario("ADMIN", "cpc" + s);
        var soloAdmin = await e.CrearUsuario("ADMIN", "cpa" + s); var personaAdmin = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={soloAdmin}");
        var admPersonaOff = await e.CrearUsuario("ADMIN", "cpo" + s); var personaOff = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={admPersonaOff}");
        await using (var db = e.NuevoContexto()) { (await db.Personas.SingleAsync(p => p.Id == personaOff)).Activo = false; await db.SaveChangesAsync(); }

        var activo = await e.Usar(consultor, sp => sp.GetRequiredService<ConsultaPermisosService>().ConsultarAsync(consultor, personaAdmin));
        Assert.True(activo.Exitoso, activo.Mensaje);
        Assert.True(activo.Data!.Persona!.EsAdmin);
        // La ficha dispone de las familias asignadas al rol ADMIN (PorFamilia) aunque ADMIN no herede por familias.
        Assert.NotEmpty(activo.Data.Roles.Single(x => x.Rol == "ADMIN").PorFamilia);
        Assert.Empty(activo.Data.Persona.Detalle!.Heredadas);

        // Persona inactiva con cuenta activa y rol ADMIN: sin acceso total ni permisos efectivos.
        var inactiva = await e.Usar(consultor, sp => sp.GetRequiredService<ConsultaPermisosService>().ConsultarAsync(consultor, personaOff));
        Assert.True(inactiva.Exitoso, inactiva.Mensaje);
        Assert.False(inactiva.Data!.Persona!.EsAdmin);
        Assert.Empty(inactiva.Data.Persona.Patentes);
    }

    [SegSqlFact]
    public async Task Auditoria_Filtros_Indicadores_ExportacionPdfExcel_ContenidoReal()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.CrearUsuario("ADMIN", "admaud" + s);
        var caja = await e.CrearUsuario("CAJA", "cajaaud" + s);
        await using (var db = e.NuevoContexto())
        {
            var ahora = DateTime.UtcNow;
            db.Auditorias.Add(new Auditoria { UsuarioId = admin, Accion = "LOGIN_EXITOSO", Entidad = "Sesion", Fecha = ahora.ToLocalTime(), FechaUtc = ahora, Resultado = "Exito", Descripcion = "=HYPERLINK(\"http://x\",\"a\")" });
            db.Auditorias.Add(new Auditoria { UsuarioId = null, Accion = "LOGIN_FALLIDO", Entidad = "Sesion", Fecha = ahora.ToLocalTime(), FechaUtc = ahora, Resultado = "Rechazado", Descripcion = "@intento" });
            await db.SaveChangesAsync();
        }
        var filtro = new AuditoriaFiltroViewModel { Modulo = "Seguridad", Desde = DateTime.UtcNow.Date, Hasta = DateTime.UtcNow.Date };
        var r = await e.Usar(admin, sp => sp.GetRequiredService<AuditoriaService>().ExportarAsync(admin, filtro));
        Assert.True(r.Exitoso, r.Mensaje);
        Assert.All(r.Data!.Registros, x => Assert.Equal("Seguridad", x.Modulo));
        Assert.True(r.Data.Resumen.LoginExitosos >= 1 && r.Data.Resumen.LoginFallidos >= 1);
        Assert.Equal(r.Data.Resumen.Total, r.Data.Registros.Count);
        Assert.DoesNotContain(r.Data.Registros, x => x.Accion == "USUARIO_CREADO");     // el filtro por módulo excluye otros

        var xlsx = AuditoriaArchivos.Excel(r.Data, DateTime.Now);
        using (var libro = new ClosedXML.Excel.XLWorkbook(new MemoryStream(xlsx)))
        {
            var h = libro.Worksheet("Eventos");
            Assert.Equal("Id", h.Cell(7, 1).GetString());
            Assert.Equal(r.Data.Registros.Count, h.LastRowUsed()!.RowNumber() - 7);
            // Ninguna celda se interpreta como fórmula.
            Assert.DoesNotContain(h.CellsUsed(), c => c.HasFormula);
            // ClosedXML convierte el apóstrofo inicial en el prefijo de texto de Excel: la celda queda como texto literal.
            Assert.Contains(h.CellsUsed(), c => c.GetString() == "=HYPERLINK(\"http://x\",\"a\")" && c.DataType == ClosedXML.Excel.XLDataType.Text && c.Style.IncludeQuotePrefix);
            Assert.Contains(h.CellsUsed(), c => c.GetString() == "@intento" && c.DataType == ClosedXML.Excel.XLDataType.Text && c.Style.IncludeQuotePrefix);
            Assert.Equal(r.Data.Resumen.Total, libro.Worksheet("Resumen").Cell(3, 2).GetValue<int>());
        }
        var pdf = AuditoriaArchivos.Pdf(r.Data, DateTime.Now);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        using (var doc = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(pdf), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import)) Assert.True(doc.PageCount >= 1);

        // Resultado vacío: archivos válidos y mensaje explícito.
        var vacio = await e.Usar(admin, sp => sp.GetRequiredService<AuditoriaService>().ExportarAsync(admin, new AuditoriaFiltroViewModel { Accion = "TURNO_REPROGRAMADO", UsuarioId = int.MaxValue }));
        Assert.True(vacio.Exitoso); Assert.Empty(vacio.Data!.Registros);
        using (var libro = new ClosedXML.Excel.XLWorkbook(new MemoryStream(AuditoriaArchivos.Excel(vacio.Data, DateTime.Now))))
            Assert.Contains(libro.Worksheet("Eventos").CellsUsed(), c => c.GetString().StartsWith("No hay eventos"));
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(AuditoriaArchivos.Pdf(vacio.Data, DateTime.Now), 0, 4));

        // Autorización: CAJA no consulta ni exporta auditoría.
        Assert.False((await e.Usar(caja, sp => sp.GetRequiredService<AuditoriaService>().ExportarAsync(caja, filtro))).Exitoso);
        Assert.Empty(await e.ErroresIntegridad());
    }

    // Semilla del recorrido por interfaz (base aislada, datos ficticios). Sólo con MC360_UI_PASSWORD definido.
    [SeedUiFact]
    public async Task Recorrido_SemillaDeUsuarios()
    {
        var clave = Environment.GetEnvironmentVariable("MC360_UI_PASSWORD");
        if (Environment.GetEnvironmentVariable("MC360_SEG_CONNECTION") == null || string.IsNullOrEmpty(clave)) return;
        await using var e = Entorno.Crear();
        foreach (var (rol, usuario) in new[] { ("ADMIN", "ui_admin"), ("CAJA", "ui_caja"), ("MECANICO", "ui_mecanico"), ("STOCK", "ui_stock") })
            if (await e.Escalar<int>($"SELECT COUNT(*) FROM Usuarios WHERE Username='{usuario}'") == 0)
                await e.CrearUsuario(rol, usuario, usuario + "@example.invalid", clave);
        if (await e.Escalar<int>("SELECT COUNT(*) FROM Usuarios WHERE Username='ui_cliente'") == 0)
            await e.CrearUsuario("CLIENTE", "ui_cliente", "ui_cliente@example.invalid", clave);
        // Idempotente: repone la invitación consumida (correo verificado) si falta.
        await using (var db = e.NuevoContexto())
        {
            var u = await db.Usuarios.SingleAsync(x => x.Username == "ui_cliente");
            if (!await db.InvitacionesCliente.AnyAsync(i => i.PersonaId == u.PersonaId && i.FechaConsumida != null && i.EmailDestino == u.EmailLogin))
            {
                var creada = DateTime.UtcNow.AddHours(-3);
                db.InvitacionesCliente.Add(new InvitacionCliente { PersonaId = u.PersonaId, EmailDestino = u.EmailLogin,
                    TokenHash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), FechaCreacion = creada,
                    FechaExpiracion = creada.AddHours(47), FechaConsumida = creada.AddHours(1) });
                await db.SaveChangesAsync();
            }
        }
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task AccesoDenegado_UnEventoPorVentana_ConcurrenteSinDuplicados_ReintentaTrasLaVentana_YFalloDeAuditoriaNoAutoriza()
    {
        await using var e = Entorno.Crear();
        var sufijo = Guid.NewGuid().ToString("N")[..8];
        var uid = await e.CrearUsuario("CAJA", "den_" + sufijo);
        var destino = "Auditoria/Index" + sufijo;
        var inicio = DateTime.UtcNow;
        AuditoriaService.RelojDenegaciones = () => inicio;
        try
        {
            // 20 denegaciones simultáneas del mismo usuario y destino: un único evento.
            await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => e.Usar(uid, sp =>
                sp.GetRequiredService<AuditoriaService>().RegistrarAccesoDenegadoAsync(uid, destino, new[] { "AUDITORIA_VER" }).ContinueWith(_ => 0))));
            Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='ACCESO_DENEGADO' AND UsuarioId={uid}"));
            // Otro destino: evento nuevo.
            await e.Usar(uid, async sp => { await sp.GetRequiredService<AuditoriaService>().RegistrarAccesoDenegadoAsync(uid, destino + "X", new[] { "AUDITORIA_VER" }); return 0; });
            Assert.Equal(2, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='ACCESO_DENEGADO' AND UsuarioId={uid}"));
            // Dentro de la ventana: sin evento. Vencida la ventana: evento nuevo.
            AuditoriaService.RelojDenegaciones = () => inicio.AddSeconds(59);
            await e.Usar(uid, async sp => { await sp.GetRequiredService<AuditoriaService>().RegistrarAccesoDenegadoAsync(uid, destino, new[] { "AUDITORIA_VER" }); return 0; });
            Assert.Equal(2, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='ACCESO_DENEGADO' AND UsuarioId={uid}"));
            AuditoriaService.RelojDenegaciones = () => inicio.AddSeconds(61);
            await e.Usar(uid, async sp => { await sp.GetRequiredService<AuditoriaService>().RegistrarAccesoDenegadoAsync(uid, destino, new[] { "AUDITORIA_VER" }); return 0; });
            Assert.Equal(3, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='ACCESO_DENEGADO' AND UsuarioId={uid}"));
            Assert.Equal(3, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='ACCESO_DENEGADO' AND UsuarioId={uid} AND Resultado='Rechazado' AND Descripcion LIKE '%AUDITORIA_VER%'"));
            // Consultar permisos (lo que hace el menú) no genera eventos.
            await e.Usar(uid, async sp => { await sp.GetRequiredService<PermisoService>().TienePermisoAsync(uid, "AUDITORIA_VER"); return 0; });
            Assert.Equal(3, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='ACCESO_DENEGADO' AND UsuarioId={uid}"));
            Assert.Empty(await e.ErroresIntegridad());

            // Auditoría caída: no lanza (la denegación se mantiene) y libera la reserva para el siguiente intento.
            var roto = new ServiceCollection().AddLogging().AddHttpContextAccessor()
                .AddDbContext<MecaniCarContext>(b => b.UseSqlServer(new SqlConnectionStringBuilder(e.Cs) { InitialCatalog = "MecaniCar360_Concurrency_" + Guid.NewGuid().ToString("N"), ConnectTimeout = 3 }.ConnectionString))
                .AddScoped<PermisoService>().AddScoped<AuditoriaService>().BuildServiceProvider();
            using (var sc = roto.CreateScope())
                await sc.ServiceProvider.GetRequiredService<AuditoriaService>().RegistrarAccesoDenegadoAsync(uid, destino + "Y", new[] { "AUDITORIA_VER" });
            await e.Usar(uid, async sp => { await sp.GetRequiredService<AuditoriaService>().RegistrarAccesoDenegadoAsync(uid, destino + "Y", new[] { "AUDITORIA_VER" }); return 0; });
            Assert.Equal(4, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='ACCESO_DENEGADO' AND UsuarioId={uid}"));
            Assert.Empty(await e.ErroresIntegridad());
        }
        finally { AuditoriaService.RelojDenegaciones = () => DateTime.UtcNow; }
    }

    // Concurrencia real: cada tarea usa su propio scope, contexto y conexión. No hay barreras que fuercen el entrelazado
    // (la limitación B1 sigue vigente: no se demuestra la espera efectiva por un bloqueo SQL); se verifica el estado persistido.
    private static readonly List<string> Errores = new();
    private static async Task<(int ok, int rechazos, int errores)> Concurrente(int n, Func<int, Task<ServiceResult>> op)
    {
        var inicio = new TaskCompletionSource();
        var tareas = Enumerable.Range(0, n).Select(i => Task.Run(async () =>
        {
            await inicio.Task;
            try { return (await op(i)).Exitoso ? 1 : 0; } catch (Exception ex) { lock (Errores) Errores.Add(ex.GetType().Name + ": " + (ex.InnerException?.Message ?? ex.Message)); return -1; }
        })).ToArray();
        inicio.SetResult();
        var r = await Task.WhenAll(tareas);
        return (r.Count(x => x == 1), r.Count(x => x == 0), r.Count(x => x == -1));
    }

    [SegSqlFact]
    public async Task Concurrencia_AsignarRolSimultaneo_UnaSolaAsignacionVigente_IntegridadValida()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.CrearUsuario("ADMIN", "admcc" + s);
        var mec = await e.CrearUsuario("MECANICO", "meccc" + s);
        var persona = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={mec}");
        var caja = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='CAJA'");
        var (ok, rech, err) = await Concurrente(8, _ => e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().AsignarRolAsync(persona, caja, admin)));
        Assert.Equal(0, err);
        Assert.Equal(1, ok);
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaRoles WHERE PersonaId={persona} AND RolId={caja} AND FechaBaja IS NULL"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='ROL_ASIGNADO' AND EntidadId={persona}"));
        // Quitar simultáneamente: una sola baja y un solo evento; stamp rotado y permisos revocados.
        var (ok2, _, err2) = await Concurrente(8, _ => e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().QuitarRolAsync(persona, caja, admin)));
        Assert.Equal(0, err2);
        Assert.Equal(1, ok2);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaRoles WHERE PersonaId={persona} AND RolId={caja} AND FechaBaja IS NULL"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='ROL_QUITADO' AND EntidadId={persona}"));
        await using (var db = e.NuevoContexto()) Assert.False(await new PermisoService(db).TienePermisoAsync(mec, "FACTURA_VER"));
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Concurrencia_UltimoAdmin_DosAdministradoresSeQuitanMutuamente_AlMenosUnoPermanece()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var a = await e.CrearUsuario("ADMIN", "ultA" + s);
        var b = await e.CrearUsuario("ADMIN", "ultB" + s);
        var pa = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={a}");
        var pb = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={b}");
        var admin = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='ADMIN'");
        // Dejar sólo a A y B como administradores efectivos activos de esta base descartable (preparación por EF no es posible
        // sin quitar roles: se usa la propia operación de negocio y se ignora si ya no hay otros).
        var (_, _, err) = await Concurrente(2, i => i == 0
            ? e.Usar(a, sp => sp.GetRequiredService<PersonaService>().QuitarRolAsync(pb, admin, a))
            : e.Usar(b, sp => sp.GetRequiredService<PersonaService>().QuitarRolAsync(pa, admin, b)));
        Assert.Equal(0, err);
        Assert.True(await e.Escalar<int>("SELECT COUNT(*) FROM Usuarios u JOIN PersonaRoles pr ON pr.PersonaId=u.PersonaId AND pr.FechaBaja IS NULL JOIN Roles r ON r.Id=pr.RolId AND r.Nombre='ADMIN' AND r.Activo=1 WHERE u.Activo=1") >= 1,
            "debe permanecer al menos un ADMIN activo");
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Concurrencia_CrearCuentaSimultanea_MismaPersonaOMismoUsername_UnicidadYUnSoloCorreo()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.CrearUsuario("ADMIN", "admcu" + s);
        async Task<int> PersonaSinCuenta(string n)
        {
            await using var db = e.NuevoContexto();
            var p = new Persona { Nombre = n, Apellido = "Conc", Dni = "6" + Random.Shared.NextInt64(10_000_000, 99_999_999), Telefono = "1100000000", Email = n + "@example.invalid", Activo = true };
            p.Roles.Add(new PersonaRol { Rol = await db.Roles.SingleAsync(r => r.Nombre == "MECANICO"), FechaAlta = DateTime.Now });
            db.Personas.Add(p); await db.SaveChangesAsync(); return p.Id;
        }
        e.Correo.Destinos.Clear(); e.Correo.Falla = false;
        var persona = await PersonaSinCuenta("misma" + s);
        var (ok, _, err) = await Concurrente(5, i => e.Usar(admin, sp => sp.GetRequiredService<UsuarioService>().CrearAsync(
            new UsuarioCreateViewModel { PersonaId = persona, Username = $"m{i}{s}", EmailLogin = $"m{i}{s}@example.invalid" }, admin)));
        Assert.True(err == 0, string.Join(" || ", Errores.Take(3)));
        Assert.Equal(1, ok);
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Usuarios WHERE PersonaId={persona}"));
        Assert.Equal(1, e.Correo.Destinos.Count(d => d.StartsWith("m") && d.EndsWith($"{s}@example.invalid")));

        var personas = new[] { await PersonaSinCuenta("p1" + s), await PersonaSinCuenta("p2" + s), await PersonaSinCuenta("p3" + s) };
        var (ok2, _, err2) = await Concurrente(3, i => e.Usar(admin, sp => sp.GetRequiredService<UsuarioService>().CrearAsync(
            new UsuarioCreateViewModel { PersonaId = personas[i], Username = "igual" + s, EmailLogin = $"igual{i}{s}@example.invalid" }, admin)));
        Assert.Equal(0, err2);
        Assert.Equal(1, ok2);
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Usuarios WHERE Username='igual{s}'"));
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Concurrencia_EscriturasMixtasSimultaneas_VerificadoresDvhDvvCoherentes()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.CrearUsuario("ADMIN", "admmx" + s);
        var destinos = new List<int>();
        for (var i = 0; i < 6; i++) destinos.Add(await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={await e.CrearUsuario("MECANICO", $"mx{i}{s}")}"));
        var stock = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='STOCK'");
        var (ok, _, err) = await Concurrente(6, i => e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().AsignarRolAsync(destinos[i], stock, admin)));
        Assert.Equal(0, err);
        Assert.Equal(6, ok);
        // Denegaciones auditadas en paralelo con las escrituras de negocio.
        await Task.WhenAll(Enumerable.Range(0, 6).Select(i => e.Usar(admin, async sp =>
        { await sp.GetRequiredService<AuditoriaService>().RegistrarAccesoDenegadoAsync(admin, $"Mixto{s}/{i}", new[] { "AUDITORIA_VER" }); return 0; })));
        Assert.Equal(6, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='ACCESO_DENEGADO' AND Descripcion LIKE 'Acceso denegado a Mixto{s}/%'"));
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Smtp_TimeoutEntregaConErrorYModificacionPosterior_CompensaSoloCuentasIntactas()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.CrearUsuario("ADMIN", "admsm" + s);
        async Task<int> PersonaSinCuenta(string n)
        {
            await using var db = e.NuevoContexto();
            var p = new Persona { Nombre = n, Apellido = "Smtp", Dni = "5" + Random.Shared.NextInt64(10_000_000, 99_999_999), Telefono = "1100000000", Email = n + "@example.invalid", Activo = true };
            p.Roles.Add(new PersonaRol { Rol = await db.Roles.SingleAsync(r => r.Nombre == "MECANICO"), FechaAlta = DateTime.Now });
            db.Personas.Add(p); await db.SaveChangesAsync(); return p.Id;
        }
        Task<ServiceResult> Crear(int persona, string user) => e.Usar(admin, sp => sp.GetRequiredService<UsuarioService>().CrearAsync(
            new UsuarioCreateViewModel { PersonaId = persona, Username = user, EmailLogin = user + "@example.invalid" }, admin));
        void Reset() { e.Correo.Destinos.Clear(); e.Correo.Falla = false; e.Correo.AlEnviar = null; e.Correo.Excepcion = null; }

        // 1) Timeout controlado: el mensaje pudo salir ("entregado pese al error"), pero la cuenta se revierte y la credencial deja de existir.
        Reset();
        var p1 = await PersonaSinCuenta("to" + s);
        e.Correo.Excepcion = new TimeoutException("SMTP simulado: tiempo agotado.");
        var r = await Crear(p1, "to" + s);
        Assert.False(r.Exitoso);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Usuarios WHERE Username='to{s}'"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='USUARIO_ALTA_REVERTIDA' AND Descripcion LIKE '%revertida%' AND EntidadId NOT IN (SELECT Id FROM Usuarios) AND Fecha >= DATEADD(MINUTE,-5,GETDATE()) AND UsuarioId={admin} AND Id=(SELECT MAX(Id) FROM Auditorias WHERE Accion='USUARIO_ALTA_REVERTIDA')"));
        // Reintento: éxito, una sola cuenta.
        Reset();
        Assert.True((await Crear(p1, "to" + s)).Exitoso);
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Usuarios WHERE PersonaId={p1}"));
        Assert.Empty(await e.ErroresIntegridad());

        // 2) Cuenta modificada legítimamente (deshabilitada por otro administrador) entre el alta y la compensación: se conserva.
        Reset();
        var p2 = await PersonaSinCuenta("md" + s);
        e.Correo.AlEnviar = async () =>
        {
            var id = await e.Escalar<int>($"SELECT Id FROM Usuarios WHERE Username='md{s}'");
            Assert.True((await e.Usar(admin, sp => sp.GetRequiredService<UsuarioService>().CambiarEstadoAsync(id, admin))).Exitoso);
        };
        e.Correo.Excepcion = new TimeoutException("SMTP simulado: tiempo agotado.");
        r = await Crear(p2, "md" + s);
        Assert.False(r.Exitoso);
        Assert.Contains("Contacte a un administrador", r.Mensaje);
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Usuarios WHERE Username='md{s}' AND Activo=0"));
        Assert.Empty(await e.ErroresIntegridad());

        // 3) Alta de personal: rol adicional asignado después del alta -> no se elimina la persona, la cuenta ni los roles.
        Reset();
        var vm = new NuevoPersonalViewModel { Nombre = "Per" + s, Apellido = "Sonal", Dni = "4" + Random.Shared.NextInt64(10_000_000, 99_999_999), Telefono = "1100000000",
            Email = $"per{s}@example.invalid", Username = "per" + s, EmailLogin = $"per{s}@example.invalid", RolId = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='MECANICO'") };
        var stock = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='STOCK'");
        e.Correo.AlEnviar = async () =>
        {
            var persona = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Username='per{s}'");
            Assert.True((await e.Usar(admin, sp => sp.GetRequiredService<PersonaService>().AsignarRolAsync(persona, stock, admin))).Exitoso);
        };
        e.Correo.Excepcion = new TimeoutException("SMTP simulado: tiempo agotado.");
        r = await e.Usar(admin, sp => sp.GetRequiredService<AltaPersonalService>().CrearAsync(vm, admin));
        Assert.False(r.Exitoso);
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Usuarios WHERE Username='per{s}'"));
        Assert.Equal(2, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaRoles pr JOIN Usuarios u ON u.PersonaId=pr.PersonaId WHERE u.Username='per{s}' AND pr.FechaBaja IS NULL"));

        // 4) Alta de personal sin modificaciones y fallo de envío: se revierte por completo; reintento posible.
        Reset();
        vm.Dni = "3" + Random.Shared.NextInt64(10_000_000, 99_999_999); vm.Username = "pe2" + s; vm.Email = vm.EmailLogin = $"pe2{s}@example.invalid";
        e.Correo.Excepcion = new TimeoutException("SMTP simulado: tiempo agotado.");
        Assert.False((await e.Usar(admin, sp => sp.GetRequiredService<AltaPersonalService>().CrearAsync(vm, admin))).Exitoso);
        Assert.Equal(0, await e.Escalar<int>("SELECT COUNT(*) FROM Usuarios WHERE Username='pe2" + s + "'"));
        Reset();
        Assert.True((await e.Usar(admin, sp => sp.GetRequiredService<AltaPersonalService>().CrearAsync(vm, admin))).Exitoso);
        // La contraseña temporal no se persiste en claro ni se audita: ninguna fila de auditoría la contiene.
        var clave = System.Text.RegularExpressions.Regex.Match(e.Correo.Cuerpo ?? "", @"contraseña temporal[^A-Za-z0-9]*([A-Za-z0-9@#$%&*!?._-]{8,})", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Groups[1].Value;
        if (clave.Length >= 8) Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Descripcion LIKE '%{clave.Replace("'", "''")}%'"));
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Seed_CatalogoAnterior_SinOrdenCerrarYConTurnoConfirmar_AgregaYRetiraSinEscalarMasQueElCatalogo()
    {
        await using var e = Entorno.Crear();
        var caja = await e.CrearUsuario("CAJA", "upc" + Guid.NewGuid().ToString("N")[..8]);
        await using (var db = e.NuevoContexto())
        {
            // Estado anterior: sin ORDEN_CERRAR y con TURNO_CONFIRMAR asociado a una familia.
            var cerrar = await db.Patentes.SingleAsync(p => p.Nombre == "ORDEN_CERRAR");
            db.FamiliaPatentes.RemoveRange(await db.FamiliaPatentes.Where(fp => fp.PatenteId == cerrar.Id).ToListAsync());
            db.Patentes.Remove(cerrar);
            var turno = new Patente { Nombre = "TURNO_CONFIRMAR", Activo = true };
            db.Patentes.Add(turno);
            db.FamiliaPatentes.Add(new FamiliaPatente { Patente = turno, Familia = await db.Familias.SingleAsync(f => f.Nombre == "TURNOS") });
            await db.SaveChangesAsync();
        }
        Assert.Empty(await e.ErroresIntegridad());
        await using (var db = e.NuevoContexto()) Assert.False(await new PermisoService(db).TienePermisoAsync(caja, "ORDEN_CERRAR"));
        await using (var db = e.NuevoContexto())
            Assert.Contains(InicializadorBD.DiagnosticarCatalogo(db), m => m.Contains("TURNO_CONFIRMAR") || m.Contains("ORDEN_CERRAR"));

        await Task.Run(() => { using var db = e.NuevoContexto(); InicializadorBD.InicializarSeguridad(db); });
        await Task.Run(() => { using var db = e.NuevoContexto(); InicializadorBD.InicializarSeguridad(db); });   // idempotente

        Assert.Equal(1, await e.Escalar<int>("SELECT COUNT(*) FROM Patentes WHERE Nombre='ORDEN_CERRAR'"));
        Assert.Equal(0, await e.Escalar<int>("SELECT COUNT(*) FROM Patentes WHERE Nombre='TURNO_CONFIRMAR'"));
        Assert.Equal(85, await e.Escalar<int>("SELECT COUNT(*) FROM Patentes"));
        await using (var db = e.NuevoContexto())
        {
            var permisos = new PermisoService(db);
            Assert.True(await permisos.TienePermisoAsync(caja, "ORDEN_CERRAR"));          // lo define el catálogo vigente para CAJA
            Assert.False(await permisos.TienePermisoAsync(caja, "AUDITORIA_VER"));        // sin escalamiento adicional
            Assert.False(await permisos.TienePermisoAsync(caja, "ROL_MODIFICAR"));
            Assert.Empty(InicializadorBD.DiagnosticarCatalogo(db));
        }
        Assert.Empty(await e.ErroresIntegridad());
    }

    // ---- Concurrencia EFECTIVA: A queda detenido dentro de su transacción, B se observa bloqueado en SQL (DMV de sólo lectura) ----

    // Fixture mínimo del taller (como el arnés, por EF y servicios reales): admin, dos mecánicos y un cliente habilitado con vehículos.
    private sealed record Taller(int Admin, int Mec1, int Mec2, int Cliente, int[] Vehiculos, DateTime Slot);
    private static async Task<Taller> TallerAsync(Entorno e)
    {
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.CrearUsuario("ADMIN", "tadm" + s);
        var m1 = await e.CrearUsuario("MECANICO", "tm1" + s); var m2 = await e.CrearUsuario("MECANICO", "tm2" + s);
        var cu = await e.CrearUsuario("CLIENTE", "tcl" + s);
        var cliente = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={cu}");
        await using var db = e.NuevoContexto();
        var u = await db.Usuarios.SingleAsync(x => x.Id == cu);
        var creada = DateTime.UtcNow.AddHours(-3);
        db.InvitacionesCliente.Add(new InvitacionCliente { PersonaId = cliente, EmailDestino = u.EmailLogin, TokenHash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            FechaCreacion = creada, FechaExpiracion = creada.AddHours(47), FechaConsumida = creada.AddHours(1), EmitidaPorUsuarioId = admin });
        var marca = new Marca { Nombre = "TT" + s }; var modelo = new Modelo { Nombre = "TT" + s, Marca = marca };
        var vehiculos = Enumerable.Range(0, 3).Select(i => new Vehiculo { Marca = marca, Modelo = modelo, Patente = "ZT" + s[..3].ToUpper() + i, Anio = 2024, Kilometraje = 100 }).ToArray();
        foreach (var v in vehiculos) db.DominiosVehiculares.Add(new DominioVehicular { PersonaId = cliente, Vehiculo = v, FechaDesde = DateTime.Now.AddDays(-1) });
        (await db.ConfiguracionRecepcion.SingleAsync()).DiasMaximosReserva = 365; // Las fechas de prueba superan el plazo predeterminado.
        await db.SaveChangesAsync();
        var slot = DateTime.Today.AddDays(60 + Random.Shared.Next(0, 240)).AddHours(10);
        while (await db.Turnos.AnyAsync(t => t.FechaInicio.Date == slot.Date) || await db.CuposRecepcionFecha.AnyAsync(x => x.Fecha == slot.Date)) slot = slot.AddDays(1);
        return new Taller(admin, m1, m2, cliente, vehiculos.Select(v => v.Id).ToArray(), slot);
    }

    private static async Task<int> OrdenAsync(Entorno e, Taller t)
    {
        int turno;
        await using (var db = e.NuevoContexto())
        {
            var tu = new Turno { ClienteId = t.Cliente, VehiculoId = t.Vehiculos[0], Tipo = TipoTurno.Diagnostico, FechaInicio = t.Slot, Motivo = "Superposición OT", Estado = EstadoTurno.Confirmado, CreadoPorUsuarioId = t.Admin };
            tu.HistorialEstados.Add(new TurnoEstadoHistorial { Estado = EstadoTurno.Confirmado, UsuarioId = t.Admin, FechaCambio = DateTime.Now, Observaciones = "fixture" });
            db.Turnos.Add(tu); await db.SaveChangesAsync(); turno = tu.Id;
        }
        var ingreso = await e.Usar(t.Admin, sp => sp.GetRequiredService<IngresoVehiculoService>().RegistrarIngresoYCrearOrdenAsync(new RegistrarIngresoViewModel
        { TurnoId = turno, VehiculoId = t.Vehiculos[0], Kilometraje = 100, NivelCombustible = MecaniCar360.Models.Enums.NivelCombustible.Medio,
          EstadoExterior = EstadoExteriorRecepcion.SinDanosVisiblesDeclarados, VerificadoConCliente = true }, t.Admin));
        Assert.True(ingreso.Exitoso, ingreso.Mensaje);
        return ingreso.Data!.Id;
    }

    [SegSqlFact]
    public async Task Superposicion_OT_TomaContraToma_EsperaSqlObservada_UnSoloGanador()
    {
        await using var e = Entorno.Crear();
        var t = await TallerAsync(e);
        var ot = await OrdenAsync(e, t);
        var r = await e.Superponer(t.Mec1, sp => sp.GetRequiredService<OrdenTrabajoService>().TomarOrdenAsync(ot, t.Mec1),
                                   t.Mec2, sp => sp.GetRequiredService<OrdenTrabajoService>().TomarOrdenAsync(ot, t.Mec2));
        Assert.True(r.SeSuperpuso, "A debe quedar dentro de su transacción mientras B opera (solapamiento demostrado)");
        Assert.True(r.BloqueoSqlObservado, "B debe observarse bloqueada por SQL (sys.dm_exec_requests) mientras A mantiene la transacción");
        Assert.True(r.A!.Exitoso); Assert.False(r.B!.Exitoso);
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Entidad='OrdenTrabajo' AND EntidadId={ot} AND Accion='ORDEN_TOMADA'"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM OrdenesTrabajo WHERE Id={ot} AND MecanicoId IS NOT NULL"));
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Superposicion_OT_InicioDeDiagnosticoDuplicado_EsperaSqlObservada_UnSoloInicio()
    {
        await using var e = Entorno.Crear();
        var t = await TallerAsync(e);
        var ot = await OrdenAsync(e, t);
        var asignada = await e.Usar(t.Admin, sp => sp.GetRequiredService<OrdenTrabajoService>().AsignarMecanicoAsync(ot, e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={t.Mec1}").Result, t.Admin));
        Assert.True(asignada.Exitoso, asignada.Mensaje);
        var r = await e.Superponer(t.Mec1, sp => sp.GetRequiredService<DiagnosticoService>().IniciarAsync(ot, t.Mec1),
                                   t.Mec1, sp => sp.GetRequiredService<DiagnosticoService>().IniciarAsync(ot, t.Mec1));
        Assert.True(r.SeSuperpuso, "A debe quedar dentro de su transacción mientras B opera (solapamiento demostrado)");
        Assert.True(r.BloqueoSqlObservado, "B debe observarse bloqueada por SQL (sys.dm_exec_requests) mientras A mantiene la transacción");
        Assert.Equal(1, new[] { r.A!.Exitoso, r.B!.Exitoso }.Count(x => x));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Entidad='OrdenTrabajo' AND EntidadId={ot} AND Accion='DIAGNOSTICO_INICIADO'"));
        Assert.Empty(await e.ErroresIntegridad());
    }

    // ---- El ADMIN ejerce también como mecánico sin necesitar el rol MECANICO ----

    private static async Task<int> PersonaDeAsync(Entorno e, int usuario) =>
        await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={usuario}");

    [SegSqlFact]
    public async Task AdminSinRolMecanico_EjerceComoMecanico_ListadoTomaAsignacionDiagnosticoPresupuestoReparacionYFinalizacion()
    {
        await using var e = Entorno.Crear();
        var t = await TallerAsync(e);
        var adminPersona = await PersonaDeAsync(e, t.Admin);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaRoles pr JOIN Roles r ON r.Id=pr.RolId WHERE pr.PersonaId={adminPersona} AND r.Nombre='MECANICO'"));
        var ot1 = await OrdenAsync(e, t);

        var mecPersona = await PersonaDeAsync(e, t.Mec1);
        var disponibles = await e.Usar(t.Admin, sp => sp.GetRequiredService<OrdenTrabajoService>().ObtenerMecanicosDisponiblesAsync(t.Admin));
        Assert.True(disponibles.Exitoso, disponibles.Mensaje);
        Assert.Contains(disponibles.Data!, p => p.Id == adminPersona);
        Assert.Contains(disponibles.Data!, p => p.Id == mecPersona);

        var toma = await e.Usar(t.Admin, sp => sp.GetRequiredService<OrdenTrabajoService>().TomarOrdenAsync(ot1, t.Admin));
        Assert.True(toma.Exitoso, toma.Mensaje);
        Assert.Equal(adminPersona, await e.Escalar<int>($"SELECT MecanicoId FROM OrdenesTrabajo WHERE Id={ot1}"));

        var turno2 = await TurnoConfirmadoAsync(e, t, 1);
        var recepcion = await e.Usar(t.Admin, sp => Recepcion(sp, t, turno2, 1));
        Assert.True(recepcion.Exitoso, recepcion.Mensaje);
        int ot2;
        await using (var db = e.NuevoContexto())
            ot2 = await db.OrdenesTrabajo.Where(o => o.IngresoVehiculo.TurnoId == turno2).Select(o => o.Id).SingleAsync();
        var asignacion = await e.Usar(t.Admin, sp => sp.GetRequiredService<OrdenTrabajoService>().AsignarMecanicoAsync(ot2, adminPersona, t.Admin));
        Assert.True(asignacion.Exitoso, asignacion.Mensaje);
        Assert.Equal(adminPersona, await e.Escalar<int>($"SELECT MecanicoId FROM OrdenesTrabajo WHERE Id={ot2}"));

        var propias = await e.Usar(t.Admin, sp => sp.GetRequiredService<OrdenTrabajoService>().ObtenerDeMecanicoAsync(adminPersona, t.Admin));
        Assert.True(propias.Exitoso, propias.Mensaje);
        Assert.Contains(propias.Data!, o => o.Id == ot1);
        Assert.Contains(propias.Data!, o => o.Id == ot2);

        var inicio = await e.Usar(t.Admin, sp => sp.GetRequiredService<DiagnosticoService>().IniciarAsync(ot1, t.Admin));
        Assert.True(inicio.Exitoso, inicio.Mensaje);
        var diagnostico = await e.Usar(t.Admin, sp => sp.GetRequiredService<DiagnosticoService>().GuardarAsync(ot1, t.Admin, "Diagnóstico registrado por el administrador como mecánico."));
        Assert.True(diagnostico.Exitoso, diagnostico.Mensaje);

        var creado = await e.Usar(t.Admin, sp => sp.GetRequiredService<PresupuestoService>().CrearAsync(ot1, t.Admin));
        Assert.True(creado.Exitoso, creado.Mensaje);
        var presupuesto = await e.Escalar<int>($"SELECT Id FROM Presupuestos WHERE OrdenTrabajoId={ot1}");
        var item = await e.Usar(t.Admin, sp => sp.GetRequiredService<PresupuestoService>().AgregarItemAsync(presupuesto, t.Admin, "Mano de obra", 1, 1000m));
        Assert.True(item.Exitoso, item.Mensaje);
        var envio = await e.Usar(t.Admin, sp => sp.GetRequiredService<PresupuestoService>().EnviarAprobacionAsync(presupuesto, t.Admin));
        Assert.True(envio.Exitoso, envio.Mensaje);
        var version = await e.Escalar<int>($"SELECT MAX(Id) FROM PresupuestoVersiones WHERE PresupuestoId={presupuesto}");

        // El ADMIN no decide en nombre del cliente: sólo el cliente titular aprueba o rechaza.
        var rechazoAdmin = await e.Usar(t.Admin, sp => sp.GetRequiredService<PresupuestoService>().RechazarAsync(version, t.Admin, "No corresponde"));
        Assert.False(rechazoAdmin.Exitoso);
        var clienteUsuario = await e.Escalar<int>($"SELECT Id FROM Usuarios WHERE PersonaId={t.Cliente}");
        var aprobada = await e.Usar(clienteUsuario, sp => sp.GetRequiredService<PresupuestoService>().AprobarAsync(version, clienteUsuario));
        Assert.True(aprobada.Exitoso, aprobada.Mensaje);

        var reparacion = await e.Usar(t.Admin, sp => sp.GetRequiredService<OrdenTrabajoService>().IniciarReparacionAsync(ot1, t.Admin));
        Assert.True(reparacion.Exitoso, reparacion.Mensaje);
        var fin = await e.Usar(t.Admin, sp => sp.GetRequiredService<OrdenTrabajoService>().FinalizarAsync(ot1, t.Admin, 2));
        Assert.True(fin.Exitoso, fin.Mensaje);
        Assert.Equal((int)EstadoOrden.Finalizado, await e.Escalar<int>($"SELECT EstadoActual FROM OrdenesTrabajo WHERE Id={ot1}"));
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task ElegibilidadTecnica_CajaStockClienteInactivoYMecanico_ConservanSusRestricciones()
    {
        await using var e = Entorno.Crear();
        var t = await TallerAsync(e);
        var s = Guid.NewGuid().ToString("N")[..8];
        var caja = await e.CrearUsuario("CAJA", "tcj" + s); var stock = await e.CrearUsuario("STOCK", "tst" + s);
        var otroAdmin = await e.CrearUsuario("ADMIN", "tin" + s);
        var cajaP = await PersonaDeAsync(e, caja); var stockP = await PersonaDeAsync(e, stock);
        var inactivoP = await PersonaDeAsync(e, otroAdmin); var adminP = await PersonaDeAsync(e, t.Admin);
        var cuentaOffAdmin = await e.CrearUsuario("ADMIN", "tof" + s); var cuentaOffP = await PersonaDeAsync(e, cuentaOffAdmin);
        var mecCuentaOff = await e.CrearUsuario("MECANICO", "tmo" + s); var mecCuentaOffP = await PersonaDeAsync(e, mecCuentaOff);
        var mecPersonaOff = await e.CrearUsuario("MECANICO", "tmp" + s); var mecPersonaOffP = await PersonaDeAsync(e, mecPersonaOff);
        await using (var db = e.NuevoContexto())
        {
            (await db.Personas.SingleAsync(p => p.Id == inactivoP)).Activo = false;
            // ADMIN con persona activa pero cuenta desactivada: no puede trabajar la orden, por lo que no es elegible.
            (await db.Usuarios.SingleAsync(u => u.Id == cuentaOffAdmin)).Activo = false;
            // MECANICO: misma exigencia (persona y cuenta activas) para listar, recibir o tomar órdenes nuevas.
            (await db.Usuarios.SingleAsync(u => u.Id == mecCuentaOff)).Activo = false;
            (await db.Personas.SingleAsync(p => p.Id == mecPersonaOffP)).Activo = false;
            await db.SaveChangesAsync();
        }
        var ot = await OrdenAsync(e, t);

        var disponibles = await e.Usar(t.Admin, sp => sp.GetRequiredService<OrdenTrabajoService>().ObtenerMecanicosDisponiblesAsync(t.Admin));
        Assert.True(disponibles.Exitoso, disponibles.Mensaje);
        var ids = disponibles.Data!.Select(p => p.Id).ToHashSet();
        Assert.Contains(adminP, ids);
        foreach (var ajeno in new[] { cajaP, stockP, t.Cliente, inactivoP, cuentaOffP, mecCuentaOffP, mecPersonaOffP }) Assert.DoesNotContain(ajeno, ids);

        foreach (var destino in new[] { cajaP, stockP, t.Cliente, inactivoP, cuentaOffP, mecCuentaOffP, mecPersonaOffP })
        {
            var r = await e.Usar(t.Admin, sp => sp.GetRequiredService<OrdenTrabajoService>().AsignarMecanicoAsync(ot, destino, t.Admin));
            Assert.False(r.Exitoso, $"La persona {destino} no es elegible como mecánico.");
        }
        foreach (var actor in new[] { caja, stock, mecCuentaOff, mecPersonaOff })
            Assert.False((await e.Usar(actor, sp => sp.GetRequiredService<OrdenTrabajoService>().TomarOrdenAsync(ot, actor))).Exitoso);
        // Sólo ADMIN asigna directamente: un mecánico no puede asignar la orden a otra persona, ni siquiera a un ADMIN.
        Assert.False((await e.Usar(t.Mec1, sp => sp.GetRequiredService<OrdenTrabajoService>().AsignarMecanicoAsync(ot, adminP, t.Mec1))).Exitoso);
        Assert.Null(await e.Escalar<int?>($"SELECT MecanicoId FROM OrdenesTrabajo WHERE Id={ot}"));
        // El mecánico conserva la toma voluntaria.
        Assert.True((await e.Usar(t.Mec1, sp => sp.GetRequiredService<OrdenTrabajoService>().TomarOrdenAsync(ot, t.Mec1))).Exitoso);
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task ElegibilidadTecnica_CombinacionHeredadaConCliente_AdminYMecanicoNoSonElegibles()
    {
        // Dato inválido simulado (legado que la regla de exclusividad ya no permite crear): se inserta a propósito con SQL en la
        // base descartable, con DVH inválido, y se elimina al final. No se debilita la guarda ni se recalcula DVH para legitimarlo.
        await using var e = Entorno.Crear();
        var t = await TallerAsync(e);
        var s = Guid.NewGuid().ToString("N")[..8];
        var admCli = await e.CrearUsuario("ADMIN", "tac" + s); var admCliP = await PersonaDeAsync(e, admCli);
        var mecCli = await e.CrearUsuario("MECANICO", "tmc" + s); var mecCliP = await PersonaDeAsync(e, mecCli);
        var rolCliente = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='CLIENTE'");
        var ot = await OrdenAsync(e, t);

        // Antes de la combinación inválida ambas personas son elegibles: el cambio posterior se debe sólo al rol CLIENTE.
        var antes = await e.Usar(t.Admin, sp => sp.GetRequiredService<OrdenTrabajoService>().ObtenerMecanicosDisponiblesAsync(t.Admin));
        Assert.True(antes.Exitoso, antes.Mensaje);
        Assert.Contains(antes.Data!, p => p.Id == admCliP);
        Assert.Contains(antes.Data!, p => p.Id == mecCliP);

        foreach (var p in new[] { admCliP, mecCliP })
            await e.Sql($"INSERT PersonaRoles (PersonaId,RolId,FechaAlta,DVH) VALUES ({p},{rolCliente},SYSDATETIME(),'{new string('A', 64)}')");
        try
        {
            var disponibles = await e.Usar(t.Admin, sp => sp.GetRequiredService<OrdenTrabajoService>().ObtenerMecanicosDisponiblesAsync(t.Admin));
            Assert.True(disponibles.Exitoso, disponibles.Mensaje);
            Assert.DoesNotContain(disponibles.Data!, p => p.Id == admCliP || p.Id == mecCliP);
            // Las personas sin combinación inválida siguen siendo elegibles.
            var adminP = await PersonaDeAsync(e, t.Admin); var mecP = await PersonaDeAsync(e, t.Mec1);
            Assert.Contains(disponibles.Data!, p => p.Id == adminP);
            Assert.Contains(disponibles.Data!, p => p.Id == mecP);

            foreach (var destino in new[] { admCliP, mecCliP })
            {
                var r = await e.Usar(t.Admin, sp => sp.GetRequiredService<OrdenTrabajoService>().AsignarMecanicoAsync(ot, destino, t.Admin));
                Assert.False(r.Exitoso);
                Assert.Contains("no es un mecánico activo", r.Mensaje);
            }
            foreach (var actor in new[] { admCli, mecCli })
                Assert.False((await e.Usar(actor, sp => sp.GetRequiredService<OrdenTrabajoService>().TomarOrdenAsync(ot, actor))).Exitoso);
            Assert.Null(await e.Escalar<int?>($"SELECT MecanicoId FROM OrdenesTrabajo WHERE Id={ot}"));
            Assert.Contains("PersonaRoles:DVH_INVALIDO", await e.ErroresIntegridad());   // el dato inválido insertado a mano se detecta
        }
        finally
        {
            foreach (var p in new[] { admCliP, mecCliP })
                await e.Sql($"DELETE PersonaRoles WHERE PersonaId={p} AND RolId={rolCliente}");
        }
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Superposicion_Turnos_MismoVehiculoYFranja_EsperaSqlObservada_UnSoloGanador()
    {
        await using var e = Entorno.Crear();
        var t = await TallerAsync(e);
        var r = await e.Superponer(t.Admin, sp => sp.GetRequiredService<TurnoService>().CrearAsync(t.Cliente, t.Vehiculos[0], TipoTurno.Diagnostico, t.Slot, "Superposición A", t.Admin),
                                   t.Admin, sp => sp.GetRequiredService<TurnoService>().CrearAsync(t.Cliente, t.Vehiculos[0], TipoTurno.Diagnostico, t.Slot, "Superposición B", t.Admin));
        Assert.True(r.SeSuperpuso, "A debe quedar dentro de su transacción mientras B opera (solapamiento demostrado)");
        Assert.True(r.BloqueoSqlObservado, "B debe observarse bloqueada por SQL (sys.dm_exec_requests) mientras A mantiene la transacción");
        Assert.Equal(1, new[] { r.A!.Exitoso, r.B!.Exitoso }.Count(x => x));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Turnos WHERE VehiculoId={t.Vehiculos[0]} AND Estado NOT IN (SELECT 99)"));
        Assert.Empty(await e.ErroresIntegridad());
    }

    private static async Task<int> TurnoConfirmadoAsync(Entorno e, Taller t, int indiceVehiculo)
    {
        await using var db = e.NuevoContexto();
        var tu = new Turno { ClienteId = t.Cliente, VehiculoId = t.Vehiculos[indiceVehiculo], Tipo = TipoTurno.Diagnostico, FechaInicio = t.Slot, Motivo = "Superposición turno", Estado = EstadoTurno.Confirmado, CreadoPorUsuarioId = t.Admin };
        tu.HistorialEstados.Add(new TurnoEstadoHistorial { Estado = EstadoTurno.Confirmado, UsuarioId = t.Admin, FechaCambio = DateTime.Now, Observaciones = "fixture" });
        db.Turnos.Add(tu); await db.SaveChangesAsync();
        return tu.Id;
    }

    private static Task<ServiceResult> Recepcion(IServiceProvider sp, Taller t, int turno, int indiceVehiculo) =>
        sp.GetRequiredService<IngresoVehiculoService>().RegistrarIngresoYCrearOrdenAsync(new RegistrarIngresoViewModel
        { TurnoId = turno, VehiculoId = t.Vehiculos[indiceVehiculo], Kilometraje = 100, NivelCombustible = MecaniCar360.Models.Enums.NivelCombustible.Medio,
          EstadoExterior = EstadoExteriorRecepcion.SinDanosVisiblesDeclarados, VerificadoConCliente = true }, t.Admin)
        .ContinueWith(x => (ServiceResult)(x.Result.Exitoso ? ServiceResult.Ok(x.Result.Mensaje) : ServiceResult.Error(x.Result.Mensaje)));

    [SegSqlFact]
    public async Task Superposicion_Turno_CancelarContraCancelar_EsperaSqlObservada_UnSoloGanador()
    {
        await using var e = Entorno.Crear();
        var t = await TallerAsync(e);
        var turno = await TurnoConfirmadoAsync(e, t, 0);
        var r = await e.Superponer(t.Admin, sp => sp.GetRequiredService<TurnoService>().CancelarAsync(turno, t.Admin, "A"),
                                   t.Admin, sp => sp.GetRequiredService<TurnoService>().CancelarAsync(turno, t.Admin, "B"));
        Assert.True(r.SeSuperpuso && r.BloqueoSqlObservado, "debe demostrarse el solapamiento con espera SQL real");
        Assert.Equal(1, new[] { r.A!.Exitoso, r.B!.Exitoso }.Count(x => x));
        Assert.Equal((int)EstadoTurno.Cancelado, await e.Escalar<int>($"SELECT Estado FROM Turnos WHERE Id={turno}"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM TurnoEstados WHERE TurnoId={turno} AND Estado={(int)EstadoTurno.Cancelado}"));
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Superposicion_Turno_CancelarContraRecepcion_AmbosOrdenes_NuncaCanceladoConOrden()
    {
        await using var e = Entorno.Crear();
        var t = await TallerAsync(e);
        // Orden 1: A = cancelación (dentro de su transacción), B = recepción.
        var t1 = await TurnoConfirmadoAsync(e, t, 0);
        var r1 = await e.Superponer(t.Admin, sp => sp.GetRequiredService<TurnoService>().CancelarAsync(t1, t.Admin, "A"),
                                    t.Admin, sp => Recepcion(sp, t, t1, 0));
        Assert.True(r1.SeSuperpuso && r1.BloqueoSqlObservado, "orden 1: solapamiento con espera SQL real");
        Assert.Equal(1, new[] { r1.A!.Exitoso, r1.B!.Exitoso }.Count(x => x));
        var ordenes1 = await e.Escalar<int>($"SELECT COUNT(*) FROM IngresosVehiculo WHERE TurnoId={t1}");
        var estado1 = await e.Escalar<int>($"SELECT Estado FROM Turnos WHERE Id={t1}");
        Assert.True((estado1 == (int)EstadoTurno.Cancelado && ordenes1 == 0) || (estado1 != (int)EstadoTurno.Cancelado && ordenes1 == 1), $"estado={estado1}, órdenes={ordenes1}");

        // Orden 2: A = recepción, B = cancelación.
        var t2 = await TurnoConfirmadoAsync(e, t, 1);
        var r2 = await e.Superponer(t.Admin, sp => Recepcion(sp, t, t2, 1),
                                    t.Admin, sp => sp.GetRequiredService<TurnoService>().CancelarAsync(t2, t.Admin, "B"));
        Assert.True(r2.SeSuperpuso && r2.BloqueoSqlObservado, "orden 2: solapamiento con espera SQL real");
        Assert.Equal(1, new[] { r2.A!.Exitoso, r2.B!.Exitoso }.Count(x => x));
        var ordenes2 = await e.Escalar<int>($"SELECT COUNT(*) FROM IngresosVehiculo WHERE TurnoId={t2}");
        var estado2 = await e.Escalar<int>($"SELECT Estado FROM Turnos WHERE Id={t2}");
        Assert.True((estado2 == (int)EstadoTurno.Cancelado && ordenes2 == 0) || (estado2 != (int)EstadoTurno.Cancelado && ordenes2 == 1), $"estado={estado2}, órdenes={ordenes2}");
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Superposicion_AsignarYQuitarRol_BloqueoSqlObservado_UnSoloGanador()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.CrearUsuario("ADMIN", "admsp" + s);
        var mec = await e.CrearUsuario("MECANICO", "mecsp" + s);
        var persona = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={mec}");
        var caja = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='CAJA'");

        var r = await e.Superponer(admin, sp => sp.GetRequiredService<PersonaService>().AsignarRolAsync(persona, caja, admin),
                                   admin, sp => sp.GetRequiredService<PersonaService>().AsignarRolAsync(persona, caja, admin));
        Assert.True(r.SeSuperpuso, "A debe quedar dentro de su transacción mientras B opera");
        Assert.True(r.BloqueoSqlObservado, "B debe observarse bloqueada por SQL mientras A mantiene la transacción");
        Assert.Equal(1, new[] { r.A!.Exitoso, r.B!.Exitoso }.Count(x => x));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaRoles WHERE PersonaId={persona} AND RolId={caja} AND FechaBaja IS NULL"));

        var q = await e.Superponer(admin, sp => sp.GetRequiredService<PersonaService>().QuitarRolAsync(persona, caja, admin),
                                   admin, sp => sp.GetRequiredService<PersonaService>().QuitarRolAsync(persona, caja, admin));
        Assert.True(q.SeSuperpuso && q.BloqueoSqlObservado);
        Assert.Equal(1, new[] { q.A!.Exitoso, q.B!.Exitoso }.Count(x => x));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='ROL_QUITADO' AND EntidadId={persona}"));
        await using (var db = e.NuevoContexto()) Assert.False(await new PermisoService(db).TienePermisoAsync(mec, "FACTURA_VER"));
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Superposicion_UltimoAdmin_RetirosCruzadosSuperpuestos_AlMenosUnoPermanece()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var a = await e.CrearUsuario("ADMIN", "spA" + s);
        var b = await e.CrearUsuario("ADMIN", "spB" + s);
        var pa = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={a}");
        var pb = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={b}");
        var admin = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='ADMIN'");
        var r = await e.Superponer(a, sp => sp.GetRequiredService<PersonaService>().QuitarRolAsync(pb, admin, a),
                                   b, sp => sp.GetRequiredService<PersonaService>().QuitarRolAsync(pa, admin, b));
        Assert.True(r.SeSuperpuso && r.BloqueoSqlObservado);
        Assert.True(await e.Escalar<int>("SELECT COUNT(*) FROM Usuarios u JOIN PersonaRoles pr ON pr.PersonaId=u.PersonaId AND pr.FechaBaja IS NULL JOIN Roles ro ON ro.Id=pr.RolId AND ro.Nombre='ADMIN' AND ro.Activo=1 WHERE u.Activo=1") >= 1);
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Superposicion_CrearCuentaMismaPersona_BloqueoSqlObservado_UnaSolaCuentaYUnCorreo()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.CrearUsuario("ADMIN", "admsc" + s);
        int persona;
        await using (var db = e.NuevoContexto())
        {
            var p = new Persona { Nombre = "sc" + s, Apellido = "Sp", Dni = "2" + Random.Shared.NextInt64(10_000_000, 99_999_999), Telefono = "1100000000", Email = $"sc{s}@example.invalid", Activo = true };
            p.Roles.Add(new PersonaRol { Rol = await db.Roles.SingleAsync(r => r.Nombre == "MECANICO"), FechaAlta = DateTime.Now });
            db.Personas.Add(p); await db.SaveChangesAsync(); persona = p.Id;
        }
        e.Correo.Destinos.Clear(); e.Correo.Falla = false; e.Correo.AlEnviar = null; e.Correo.Excepcion = null;
        Task<ServiceResult> Crear(IServiceProvider sp, string u) => sp.GetRequiredService<UsuarioService>().CrearAsync(
            new UsuarioCreateViewModel { PersonaId = persona, Username = u + s, EmailLogin = $"{u}{s}@example.invalid" }, admin);
        var r = await e.Superponer(admin, sp => Crear(sp, "ua"), admin, sp => Crear(sp, "ub"));
        Assert.True(r.SeSuperpuso, "A debe quedar dentro de su transacción");
        Assert.True(r.BloqueoSqlObservado, "B debe observarse bloqueada por SQL");
        Assert.Equal(1, new[] { r.A!.Exitoso, r.B!.Exitoso }.Count(x => x));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Usuarios WHERE PersonaId={persona}"));
        Assert.Single(e.Correo.Destinos);
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Superposicion_EscrituraProtegidaContraAccesoDenegado_VerificadoresCoherentes()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..8];
        var admin = await e.CrearUsuario("ADMIN", "admdv" + s);
        var mec = await e.CrearUsuario("MECANICO", "mecdv" + s);
        var persona = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={mec}");
        var stock = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='STOCK'");
        var r = await e.Superponer(admin, sp => sp.GetRequiredService<PersonaService>().AsignarRolAsync(persona, stock, admin),
                                   mec, async sp => { await sp.GetRequiredService<AuditoriaService>().RegistrarAccesoDenegadoAsync(mec, "Auditoria/Index" + s, new[] { "AUDITORIA_VER" }); return ServiceResult.Ok("ok"); });
        Assert.True(r.SeSuperpuso);
        Assert.True(r.A!.Exitoso);
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='ACCESO_DENEGADO' AND UsuarioId={mec} AND Descripcion LIKE '%Auditoria/Index{s}%'"));
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaRoles WHERE PersonaId={persona} AND RolId={stock} AND FechaBaja IS NULL"));
        Assert.Empty(await e.ErroresIntegridad());
        // El bloqueo SQL sobre la escritura de auditoría depende de si Auditorias integra DVH/DVV; se informa sin afirmarlo.
        output.WriteLine("Bloqueo SQL observado en el registro de ACCESO_DENEGADO: " + r.BloqueoSqlObservado);
    }

    // =====================================================================
    // Revisión del PR #8: compensaciones, edición concurrente, Down, exportación consistente
    // =====================================================================

    private sealed class AntesDeTransaccion : DbTransactionInterceptor
    {
        public Func<Task>? Accion;
        private int usado;
        public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(DbConnection connection,
            TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result, CancellationToken ct = default)
        {
            if (Accion != null && eventData.IsolationLevel == System.Data.IsolationLevel.Serializable && Interlocked.Exchange(ref usado, 1) == 0) await Accion();
            return result;
        }
    }

    private sealed class AntesDeLecturaDeFilas : DbCommandInterceptor
    {
        public Func<Task>? Accion;
        private int usado;
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand c,
            CommandEventData e, InterceptionResult<DbDataReader> r, CancellationToken ct = default)
        {
            // La consulta de filas del export es la única con TOP y la columna Descripcion.
            if (Accion != null && c.CommandText.Contains("TOP(") && c.CommandText.Contains("Descripcion") && Interlocked.Exchange(ref usado, 1) == 0)
                await Accion();
            return r;
        }
    }

    private static async Task<T> UsarConProveedor<T>(Entorno e, ServiceProvider sp, int actor, Func<IServiceProvider, Task<T>> op)
    {
        using var scope = sp.CreateScope();
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
        { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, actor.ToString()) }, "fixture")) };
        return await op(scope.ServiceProvider);
    }

    private static async Task EventoAjenoAsync(Entorno e, int actor, string entidad, int entidadId)
    {
        await using var db = e.NuevoContexto();
        db.Auditorias.Add(new Auditoria { UsuarioId = actor, Accion = "USUARIO_MODIFICADO", Entidad = entidad, EntidadId = entidadId,
            Descripcion = "Edición de otro administrador", Fecha = DateTime.Now, FechaUtc = DateTime.UtcNow, Resultado = "Exito" });
        await db.SaveChangesAsync();
    }

    [SegSqlFact]
    public async Task Compensacion_UsuarioService_SoloRevierteLaCuentaIntacta_CualquierModificacionLaConserva()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..6];
        var admin = await e.CrearUsuario("ADMIN", "admcu" + s);
        var otro = await e.CrearUsuario("ADMIN", "admcv" + s);
        async Task<int> PersonaSinCuenta(string n)
        {
            await using var db = e.NuevoContexto();
            var p = new Persona { Nombre = n, Apellido = "Comp", Dni = "7" + Random.Shared.NextInt64(10_000_000, 99_999_999), Telefono = "1100000000", Email = n + "@example.invalid", Activo = true };
            p.Roles.Add(new PersonaRol { Rol = await db.Roles.SingleAsync(r => r.Nombre == "MECANICO"), FechaAlta = DateTime.Now });
            db.Personas.Add(p); await db.SaveChangesAsync(); return p.Id;
        }
        var escenarios = new (string Nombre, Func<Entorno, int, string, Task> Modificar)[]
        {
            ("pw", async (en, id, u) => { await using var db = en.NuevoContexto(); (await db.Usuarios.SingleAsync(x => x.Id == id)).PasswordHash = BCrypt.Net.BCrypt.HashPassword("Otra!9zzzz"); await db.SaveChangesAsync(); }),
            ("st", async (en, id, u) => { await using var db = en.NuevoContexto(); (await db.Usuarios.SingleAsync(x => x.Id == id)).SecurityStamp = Guid.NewGuid().ToString("N"); await db.SaveChangesAsync(); }),
            ("em", async (en, id, u) => { await using var db = en.NuevoContexto(); (await db.Usuarios.SingleAsync(x => x.Id == id)).EmailLogin = u + "x@example.invalid"; await db.SaveChangesAsync(); }),
            ("un", async (en, id, u) => { await using var db = en.NuevoContexto(); (await db.Usuarios.SingleAsync(x => x.Id == id)).Username = u + "x"; await db.SaveChangesAsync(); }),
            ("ac", async (en, id, u) => { await using var db = en.NuevoContexto(); (await db.Usuarios.SingleAsync(x => x.Id == id)).Activo = false; await db.SaveChangesAsync(); }),
            ("pl", async (en, id, u) => { await using var db = en.NuevoContexto(); (await db.Usuarios.SingleAsync(x => x.Id == id)).PrimerLogin = false; await db.SaveChangesAsync(); }),
            ("ev", async (en, id, u) => await EventoAjenoAsync(en, otro, "Usuario", id)),
        };
        foreach (var (nombre, modificar) in escenarios)
        {
            var user = nombre + s;
            var persona = await PersonaSinCuenta(user);
            e.Correo.Destinos.Clear(); e.Correo.Falla = false;
            e.Correo.AlEnviar = async () => await modificar(e, await e.Escalar<int>($"SELECT Id FROM Usuarios WHERE PersonaId={persona}"), user);
            e.Correo.Excepcion = new TimeoutException("SMTP simulado.");
            var r = await e.Usar(admin, sp => sp.GetRequiredService<UsuarioService>().CrearAsync(
                new UsuarioCreateViewModel { PersonaId = persona, Username = user, EmailLogin = user + "@example.invalid" }, admin));
            Assert.False(r.Exitoso);
            Assert.Contains("Contacte a un administrador", r.Mensaje);
            Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Usuarios WHERE PersonaId={persona}"));
            Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='USUARIO_ALTA_REVERTIDA' AND Descripcion LIKE '%cuenta revertida%' AND EntidadId IN (SELECT Id FROM Usuarios WHERE PersonaId={persona})"));
        }
        // Intacta: se revierte y permite reintentar.
        var pi = await PersonaSinCuenta("in" + s);
        e.Correo.AlEnviar = null; e.Correo.Excepcion = new TimeoutException("SMTP simulado.");
        Assert.False((await e.Usar(admin, sp => sp.GetRequiredService<UsuarioService>().CrearAsync(
            new UsuarioCreateViewModel { PersonaId = pi, Username = "in" + s, EmailLogin = $"in{s}@example.invalid" }, admin))).Exitoso);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Usuarios WHERE PersonaId={pi}"));
        e.Correo.Excepcion = null;
        Assert.True((await e.Usar(admin, sp => sp.GetRequiredService<UsuarioService>().CrearAsync(
            new UsuarioCreateViewModel { PersonaId = pi, Username = "in" + s, EmailLogin = $"in{s}@example.invalid" }, admin))).Exitoso);
        e.Correo.AlEnviar = null;
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task Compensacion_AltaPersonal_SoloRevierteElAltaIntacta_RolExactoYEdicionesDeOtroAdminLaConservan()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..6];
        var admin = await e.CrearUsuario("ADMIN", "admap" + s);
        var otro = await e.CrearUsuario("ADMIN", "admaq" + s);
        var rolMec = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='MECANICO'");
        var rolCaja = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='CAJA'");
        var rolStock = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='STOCK'");
        NuevoPersonalViewModel Vm(string n) => new() { Nombre = n, Apellido = "Alta", Dni = "2" + Random.Shared.NextInt64(10_000_000, 99_999_999), Telefono = "1100000000",
            Email = n + "@example.invalid", Username = n, EmailLogin = n + "@example.invalid", RolId = rolMec };
        async Task<(int Persona, int Usuario)> Ids(string n) =>
            (await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Username='{n}'"), await e.Escalar<int>($"SELECT Id FROM Usuarios WHERE Username='{n}'"));
        async Task Usr(string n, Action<Usuario> cambio) { var (_, u) = await Ids(n); await using var db = e.NuevoContexto(); var x = await db.Usuarios.SingleAsync(y => y.Id == u); cambio(x); await db.SaveChangesAsync(); }
        async Task Per(string n, Action<Persona> cambio) { var (p, _) = await Ids(n); await using var db = e.NuevoContexto(); var x = await db.Personas.SingleAsync(y => y.Id == p); cambio(x); await db.SaveChangesAsync(); }
        var escenarios = new (string Nombre, Func<string, Task> Modificar)[]
        {
            ("tel", n => Per(n, p => p.Telefono = "1199999999")),
            ("nom", n => Per(n, p => p.Nombre = "Editado")),
            ("pem", n => Per(n, p => p.Email = "otro" + n + "@example.invalid")),
            ("pac", n => Per(n, p => p.Activo = false)),
            ("pw", n => Usr(n, u => u.PasswordHash = BCrypt.Net.BCrypt.HashPassword("Otra!9zzzz"))),
            ("st", n => Usr(n, u => u.SecurityStamp = Guid.NewGuid().ToString("N"))),
            ("lem", n => Usr(n, u => u.EmailLogin = "x" + n + "@example.invalid")),
            ("usn", n => Usr(n, u => u.Username = n + "x")),
            ("uac", n => Usr(n, u => u.Activo = false)),
            ("plg", n => Usr(n, u => u.PrimerLogin = false)),
            ("ev", async n => { var (p, _) = await Ids(n); await EventoAjenoAsync(e, otro, "Persona", p); }),
            // Mismo CONTEO de roles (uno), pero otro rol: el rol exacto debe coincidir.
            ("cambiorol", async n =>
            {
                var (p, _) = await Ids(n); await using var db = e.NuevoContexto();
                db.PersonaRoles.Remove(await db.PersonaRoles.SingleAsync(r => r.PersonaId == p));
                db.PersonaRoles.Add(new PersonaRol { PersonaId = p, RolId = rolCaja, FechaAlta = DateTime.Now, OtorgadoPorUsuarioId = otro });
                await db.SaveChangesAsync();
            }),
            ("fechas", async n => { var (p, _) = await Ids(n); await using var db = e.NuevoContexto(); (await db.PersonaRoles.SingleAsync(r => r.PersonaId == p)).FechaAlta = DateTime.Now.AddDays(-3); await db.SaveChangesAsync(); }),
            ("rolextra", async n => { var (p, _) = await Ids(n); await using var db = e.NuevoContexto(); db.PersonaRoles.Add(new PersonaRol { PersonaId = p, RolId = rolStock, FechaAlta = DateTime.Now, OtorgadoPorUsuarioId = otro }); await db.SaveChangesAsync(); }),
        };
        foreach (var (nombre, modificar) in escenarios)
        {
            var vm = Vm(nombre + s);
            e.Correo.Falla = false;
            e.Correo.AlEnviar = () => modificar(vm.Username);
            e.Correo.Excepcion = new TimeoutException("SMTP simulado.");
            var r = await e.Usar(admin, sp => sp.GetRequiredService<AltaPersonalService>().CrearAsync(vm, admin));
            Assert.False(r.Exitoso);
            Assert.True(r.Mensaje.Contains("Contacte a un administrador"), $"{nombre}: la alta modificada debe conservarse. {r.Mensaje}");
            Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM Personas WHERE Dni='{vm.Dni}'"));
            Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='USUARIO_ALTA_REVERTIDA' AND Descripcion LIKE '%alta de personal revertida%' AND UsuarioId={admin} AND Fecha >= DATEADD(MINUTE,-2,GETDATE()) AND EntidadId IN (SELECT Id FROM Usuarios WHERE Username IN ('{vm.Username}','{vm.Username}x'))"));
        }
        // Intacta: se revierte por completo y el reintento con los mismos datos funciona.
        var vi = Vm("ok" + s);
        e.Correo.AlEnviar = null; e.Correo.Excepcion = new TimeoutException("SMTP simulado.");
        Assert.False((await e.Usar(admin, sp => sp.GetRequiredService<AltaPersonalService>().CrearAsync(vi, admin))).Exitoso);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Personas WHERE Dni='{vi.Dni}'"));
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Usuarios WHERE Username='{vi.Username}'"));
        e.Correo.Excepcion = null;
        Assert.True((await e.Usar(admin, sp => sp.GetRequiredService<AltaPersonalService>().CrearAsync(vi, admin))).Exitoso);
        Assert.Empty(await e.ErroresIntegridad());
    }

    [SegSqlFact]
    public async Task EditarUsuario_ModificacionSimultaneaEntreLaComprobacionYLaTransaccion_NoEludeLasRestricciones()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..6];
        var admin = await e.CrearUsuario("ADMIN", "admed" + s);
        var adminB = await e.CrearUsuario("ADMIN", "admef" + s);
        async Task<(int Id, string Email, string Stamp)> Estado(int id)
        {
            await using var db = e.NuevoContexto();
            var u = await db.Usuarios.AsNoTracking().SingleAsync(x => x.Id == id); return (u.Id, u.EmailLogin, u.SecurityStamp);
        }
        // Ejecuta EditarAsync con una modificación concurrente confirmada JUSTO antes de abrir la transacción del servicio.
        async Task<ServiceResult> Editar(int actor, UsuarioEditViewModel vm, Func<Task> concurrente)
        {
            var hook = new AntesDeTransaccion { Accion = concurrente };
            await using var sp = e.Construir("MC360_E_" + Guid.NewGuid().ToString("N")[..8], hook);
            return await UsarConProveedor(e, sp, actor, p => p.GetRequiredService<UsuarioService>().EditarAsync(vm, actor));
        }
        UsuarioEditViewModel Vm(int id, string user, string email) => new() { Id = id, Username = user, EmailLogin = email };

        // a) Un empleado NO puede pasar a ser CLIENTE (exclusividad): la asignación concurrente es rechazada por la capa de
        //    persistencia y el cambio de email legítimo se completa. (Antes de la regla de exclusividad este caso se rechazaba aquí.)
        var m1 = await e.CrearUsuario("MECANICO", "ma" + s);
        var antes = await Estado(m1);
        var rolCliente = await e.Escalar<int>("SELECT Id FROM Roles WHERE Nombre='CLIENTE'");
        var r = await Editar(admin, Vm(m1, "ma" + s, "nuevoa" + s + "@example.invalid"), async () =>
        {
            var p = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={m1}");
            await using var db = e.NuevoContexto();
            db.PersonaRoles.Add(new PersonaRol { PersonaId = p, RolId = rolCliente, FechaAlta = DateTime.Now });
            await Assert.ThrowsAsync<MecaniCar360.Data.ExclusividadClienteException>(() => db.SaveChangesAsync());
        });
        Assert.True(r.Exitoso, r.Mensaje);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM PersonaRoles pr JOIN Usuarios u ON u.PersonaId=pr.PersonaId WHERE u.Id={m1} AND pr.RolId={rolCliente}"));

        // b) Otro usuario toma el nombre de usuario pedido: rechazo ordenado (no error 500).
        var m2 = await e.CrearUsuario("MECANICO", "mb" + s);
        antes = await Estado(m2);
        r = await Editar(admin, Vm(m2, "tomado" + s, antes.Email), async () => { await e.CrearUsuario("CAJA", "tomado" + s); });
        Assert.False(r.Exitoso); Assert.Contains("nombre", r.Mensaje);
        Assert.Equal(antes, await Estado(m2));

        // c) Otro usuario toma el email pedido.
        var m3 = await e.CrearUsuario("MECANICO", "mc" + s);
        antes = await Estado(m3);
        r = await Editar(admin, Vm(m3, "mc" + s, "tomadoe" + s + "@example.invalid"), async () => { await e.CrearUsuario("CAJA", "tomadoe" + s, "tomadoe" + s + "@example.invalid"); });
        Assert.False(r.Exitoso); Assert.Contains("email", r.Mensaje, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(antes, await Estado(m3));

        // d) El solicitante deja de ser administrador antes de la transacción: no puede cambiar el email de acceso.
        var caja = await e.CrearUsuario("ADMIN", "cx" + s);
        var m4 = await e.CrearUsuario("MECANICO", "md" + s);
        antes = await Estado(m4);
        r = await Editar(caja, Vm(m4, "md" + s, "nuevod" + s + "@example.invalid"), async () =>
        {
            // Escritura legítima (con DVH/DVV): se le retira el rol ADMIN al solicitante.
            var p = await e.Escalar<int>($"SELECT PersonaId FROM Usuarios WHERE Id={caja}");
            await using var db = e.NuevoContexto();
            foreach (var pr in await db.PersonaRoles.Where(x => x.PersonaId == p && x.FechaBaja == null).ToListAsync()) pr.FechaBaja = DateTime.Now;
            await db.SaveChangesAsync();
        });
        Assert.False(r.Exitoso);
        Assert.Equal(antes, await Estado(m4));

        // e) Otro administrador cambia el email del destinatario al mismo que se pide: ya no hay cambio de email
        //    (no se rota el stamp, no se avisa a nadie).
        var m5 = await e.CrearUsuario("MECANICO", "me" + s);
        var pedido = "igual" + s + "@example.invalid";
        e.Correo.Destinos.Clear();
        var stamp5 = (await Estado(m5)).Stamp;
        r = await Editar(admin, Vm(m5, "me" + s, pedido), async () => { await using var db = e.NuevoContexto(); (await db.Usuarios.SingleAsync(x => x.Id == m5)).EmailLogin = pedido; await db.SaveChangesAsync(); });
        Assert.True(r.Exitoso, r.Mensaje);
        Assert.Equal(stamp5, (await Estado(m5)).Stamp);
        Assert.Empty(e.Correo.Destinos);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='USUARIO_EMAIL_CAMBIADO' AND EntidadId={m5}"));

        // f) El email anterior es el realmente reemplazado: el aviso va a ese correo, no al que se vio antes de competir.
        var m6 = await e.CrearUsuario("MECANICO", "mf" + s);
        var visto = (await Estado(m6)).Email; var real = "real" + s + "@example.invalid";
        e.Correo.Destinos.Clear();
        r = await Editar(admin, Vm(m6, "mf" + s, "final" + s + "@example.invalid"), async () => { await using var db = e.NuevoContexto(); (await db.Usuarios.SingleAsync(x => x.Id == m6)).EmailLogin = real; await db.SaveChangesAsync(); });
        Assert.True(r.Exitoso, r.Mensaje);
        Assert.Equal(new[] { real }, e.Correo.Destinos.ToArray());
        Assert.DoesNotContain(visto, e.Correo.Destinos);
    }



    [SegSqlFact]
    public async Task ExportarAuditoria_EscrituraConcurrenteEntreIndicadoresYFilas_DevuelveUnaVistaConsistente()
    {
        await using var e = Entorno.Crear();
        var s = Guid.NewGuid().ToString("N")[..6];
        var admin = await e.CrearUsuario("ADMIN", "admex" + s);
        var actor = await e.CrearUsuario("MECANICO", "actex" + s);
        for (var i = 0; i < 3; i++) await EventoAjenoAsync(e, actor, "Usuario", actor);
        var filtro = new AuditoriaFiltroViewModel { UsuarioId = actor };
        // Un evento nuevo del mismo actor se confirma DESPUÉS de calcular los indicadores y ANTES de leer las filas.
        var hook = new AntesDeLecturaDeFilas { Accion = () => EventoAjenoAsync(e, actor, "Usuario", actor) };
        await using var sp = e.Construir("MC360_X_" + Guid.NewGuid().ToString("N")[..8], hook);
        var r = await UsarConProveedor(e, sp, admin, p => p.GetRequiredService<AuditoriaService>().ExportarAsync(admin, filtro));
        Assert.True(r.Exitoso, r.Mensaje);
        Assert.Equal(4, r.Data!.Registros.Count);
        Assert.Equal(r.Data.Registros.Count, r.Data.Resumen.Total);
        Assert.Equal(r.Data.Resumen.Total, r.Data.Resumen.PorResultado.Sum(x => x.Cantidad));
        Assert.False(r.Data.Truncada);
        Assert.Empty(await e.ErroresIntegridad());
    }

    // Patente registrada antes de la normalización (con guiones): el alta canónicamente igual se rechaza,
    // la búsqueda la encuentra y la edición sin cambio de patente conserva el valor histórico.
    [SegSqlFact]
    public async Task Patente_HistoricaConSeparadores_BloqueaDuplicadoCanonicoYSeEditaSinCambio()
    {
        await using var e = Entorno.Crear();
        var t = await TallerAsync(e);
        var n = Random.Shared.Next(100, 1000);
        var historica = $"ZH-{n}-QQ";
        int historicoId;
        await using (var db = e.NuevoContexto())
        {
            var v = new Vehiculo { Patente = historica, Anio = 2015, MarcaManual = "Historico", ModeloManual = "Historico", Activo = true, FechaCreacion = DateTime.Now };
            db.Vehiculos.Add(v); await db.SaveChangesAsync(); historicoId = v.Id;
        }

        var alta = await e.Usar(t.Admin, sp => sp.GetRequiredService<VehiculoService>().CrearAsync(
            new Vehiculo { Patente = $"zh{n}qq", Anio = 2020, MarcaManual = "Otra", ModeloManual = "Otra" }, t.Admin));
        Assert.False(alta.Exitoso);
        Assert.Equal("Ya existe un vehículo con esa patente.", alta.Mensaje);

        var buscada = await e.Usar(t.Admin, sp => sp.GetRequiredService<VehiculoService>().ObtenerPorPatenteAsync($"ZH {n} QQ", t.Admin));
        Assert.True(buscada.Exitoso, buscada.Mensaje);
        Assert.Equal(historicoId, buscada.Data!.Id);

        var edicion = await e.Usar(t.Admin, sp => sp.GetRequiredService<VehiculoService>().EditarAsync(
            new Vehiculo { Id = historicoId, Patente = $"zh{n}qq", Anio = 2015, Color = "Verde", MarcaManual = "Historico", ModeloManual = "Historico" }, t.Admin));
        Assert.True(edicion.Exitoso, edicion.Mensaje);
        await using (var db = e.NuevoContexto())
        {
            var v = await db.Vehiculos.AsNoTracking().SingleAsync(x => x.Id == historicoId);
            Assert.Equal(historica, v.Patente);
            Assert.Equal("Verde", v.Color);
            Assert.Equal(1, await VehiculoService.ConPatenteCanonica(db.Vehiculos, $"ZH{n}QQ").CountAsync());
        }

        // Históricas con tabulación y espacio duro internos (el código anterior sólo hacía Trim/ToUpper).
        foreach (var (sep, prefijo) in new[] { ("\t", "ZJ"), (" ", "ZK") })
        {
            await using (var db = e.NuevoContexto())
            {
                db.Vehiculos.Add(new Vehiculo { Patente = $"{prefijo}{sep}{n}{sep}QQ", Anio = 2015, MarcaManual = "Historico", ModeloManual = "Historico", Activo = true, FechaCreacion = DateTime.Now });
                await db.SaveChangesAsync();
            }
            var duplicada = await e.Usar(t.Admin, sp => sp.GetRequiredService<VehiculoService>().CrearAsync(
                new Vehiculo { Patente = $"{prefijo}{n}QQ", Anio = 2020, MarcaManual = "Otra", ModeloManual = "Otra" }, t.Admin));
            Assert.False(duplicada.Exitoso);
            Assert.Equal("Ya existe un vehículo con esa patente.", duplicada.Mensaje);
            var encontrada = await e.Usar(t.Admin, sp => sp.GetRequiredService<VehiculoService>().ObtenerPorPatenteAsync($"{prefijo}-{n}-QQ", t.Admin));
            Assert.True(encontrada.Exitoso, encontrada.Mensaje);
        }
        Assert.Empty(await e.ErroresIntegridad());
    }
}

internal static class TallerServiciosPrueba
{
    // Grafo de servicios reales del taller (turnos, órdenes, recepción) para las pruebas de superposición.
    public static IServiceCollection AgregarTaller(this IServiceCollection s) => s
        .AddScoped<IdentidadClienteService>().AddScoped<ClienteHabilitadoService>().AddScoped<RecepcionAgendaService>().AddScoped<StockService>()
        .AddScoped<NotificacionService>().AddScoped<AgendaService>().AddScoped<VehiculoService>().AddScoped<DominioVehicularService>()
        .AddScoped<TurnoService>().AddScoped<OrdenTrabajoService>().AddScoped<MecaniCar360.Patterns.Observer.OrdenSubject>()
        .AddScoped<MecaniCar360.Patterns.State.OrdenStateService>().AddScoped<DiagnosticoService>().AddScoped<IngresoVehiculoService>().AddScoped<PresupuestoService>()
        .AddSingleton(BloqueoCuentaOpciones.Predeterminada).AddScoped<BloqueoCuentaService>().AddScoped<AccountService>()
        .AddSingleton<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider())
        .AddSingleton<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>(new EntornoDesarrolloPrueba()).AddScoped<SeguridadClienteService>();
}

internal sealed class EntornoDesarrolloPrueba : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
{
    public string EnvironmentName { get; set; } = "Development";
    public string ApplicationName { get; set; } = "MecaniCar360.Tests";
    public string ContentRootPath { get; set; } = "";
    public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
    public string WebRootPath { get; set; } = "";
    public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
}
