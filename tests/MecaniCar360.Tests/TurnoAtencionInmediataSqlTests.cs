using System.Security.Claims;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static MecaniCar360.Services.PermisosIndividualesService;

namespace MecaniCar360.Tests;

// Opt-in (MC360_SEG_CONNECTION, base aislada MecaniCar360_Concurrency_<GUID>). Las escrituras pasan por servicios o por EF
// (coordinador DVH/DVV); el SQL directo sólo lee. Datos ficticios (example.invalid).
[Collection(BaseSeguridadCompartida.Nombre)]
public sealed class TurnoAtencionInmediataSqlTests
{
    private const string Motivo = "Ajuste operativo autorizado por la jefatura";

    // Grilla de todo el día: la atención inmediata no depende de la hora de ejecución de la prueba.
    private static readonly Dictionary<string, string?> TodoElDia = new()
    {
        ["ConfiguracionTaller:HoraApertura"] = "00:00", ["ConfiguracionTaller:HoraCierre"] = "23:59",
        ["ConfiguracionTaller:MargenDespuesAperturaMinutos"] = "0", ["ConfiguracionTaller:MargenAntesCierreMinutos"] = "0",
        ["ConfiguracionTaller:DuracionFranjaTurnoMinutos"] = "1", ["ConfiguracionTaller:TurnosPorFranja"] = "50"
    };

    private sealed record Cliente(int UsuarioId, int PersonaId, int[] Vehiculos);

    private sealed class Entorno : IAsyncDisposable
    {
        public string Cs = "";
        public DbContextOptions<MecaniCarContext> Opciones = null!;
        public ServiceProvider Servicios = null!;

        public static async Task<Entorno> CrearAsync(Dictionary<string, string?>? taller = null)
        {
            var cs = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("MC360_SEG_CONNECTION"));
            Assert.True(cs.DataSource == @"BOOK-JKTL5UI49E\CABRALPEDRO" && cs.InitialCatalog.StartsWith("MecaniCar360_Concurrency_")
                && cs.IntegratedSecurity, "Sólo una base aislada MecaniCar360_Concurrency_<GUID> está permitida.");
            var valores = new Dictionary<string, string?>
            {
                ["Invitaciones:UrlBase"] = "http://localhost:5190", ["Smtp:Host"] = "127.0.0.1", ["Smtp:Port"] = "1",
                ["Smtp:User"] = "fixture@example.invalid", ["Smtp:Password"] = "fixture", ["Smtp:EnableSsl"] = "false"
            };
            foreach (var par in taller ?? new()) valores[par.Key] = par.Value;
            var config = new ConfigurationBuilder().AddInMemoryCollection(valores).Build();
            var e = new Entorno { Cs = cs.ConnectionString };
            e.Opciones = new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(cs.ConnectionString).Options;
            e.Servicios = new ServiceCollection().AddLogging().AddHttpContextAccessor()
                .AddDbContext<MecaniCarContext>(b => b.UseSqlServer(cs.ConnectionString))
                .AddSingleton<IConfiguration>(config)
                .AddSingleton<EmailService>(new EmailService(config))
                .AddScoped<PermisoService>().AddScoped<AuditoriaService>().AddScoped<UsuarioService>()
                .AddScoped<PersonaService>().AddScoped<AltaPersonalService>().AddScoped<ConsultaPermisosService>()
                .AddScoped<PermisosIndividualesService>()
                .AgregarTaller()
                .BuildServiceProvider();
            // Evita que un cambio de día durante la prueba mueva la hora del servidor a 00:00 de otro día de cupo.
            while (DateTime.Now.TimeOfDay > new TimeSpan(23, 58, 30)) await Task.Delay(1000);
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

        public async Task<List<string>> Errores()
        {
            await using var db = Ctx();
            var r = await new IntegridadService(db).VerificarAsync();
            return r.Errores.Select(x => $"{x.Entidad}:{x.Tipo}").ToList();
        }

        public async Task<(int UsuarioId, int PersonaId)> Usuario(string rol, string prefijo)
        {
            await using var db = Ctx();
            var p = new Persona { Nombre = prefijo, Apellido = "Prueba", Dni = "8" + Random.Shared.NextInt64(10_000_000, 99_999_999),
                Telefono = "1100000000", Email = prefijo + "@example.invalid", Activo = true };
            p.Roles.Add(new PersonaRol { Rol = await db.Roles.SingleAsync(x => x.Nombre == rol), FechaAlta = DateTime.Now });
            var u = new Usuario { Persona = p, Username = prefijo, EmailLogin = prefijo + "@example.invalid",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Fixture!9a" + Guid.NewGuid().ToString("N")),
                Activo = true, PrimerLogin = false, FechaCreacion = DateTime.Now, SecurityStamp = Guid.NewGuid().ToString("N") };
            db.Usuarios.Add(u); await db.SaveChangesAsync();
            return (u.Id, p.Id);
        }

        // Cliente habilitado (invitación consumida) con dos vehículos de su titularidad.
        public async Task<Cliente> ClienteHabilitado(string s)
        {
            var (usuario, persona) = await Usuario("CLIENTE", "cli" + s);
            await using var db = Ctx();
            var u = await db.Usuarios.SingleAsync(x => x.Id == usuario);
            var creada = DateTime.UtcNow.AddHours(-3);
            db.InvitacionesCliente.Add(new InvitacionCliente { PersonaId = persona, EmailDestino = u.EmailLogin,
                TokenHash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"), FechaCreacion = creada,
                FechaExpiracion = creada.AddHours(47), FechaConsumida = creada.AddHours(1) });
            var marca = new Marca { Nombre = "AI" + s }; var modelo = new Modelo { Nombre = "AI" + s, Marca = marca };
            var vehiculos = Enumerable.Range(0, 2).Select(i => new Vehiculo { Marca = marca, Modelo = modelo,
                Patente = "AI" + s[..3].ToUpper() + i, Anio = 2024, Kilometraje = 100 }).ToArray();
            foreach (var v in vehiculos) db.DominiosVehiculares.Add(new DominioVehicular { PersonaId = persona, Vehiculo = v, FechaDesde = DateTime.Now.AddDays(-1) });
            (await db.ConfiguracionRecepcion.SingleAsync()).DiasMaximosReserva = 365; // Las fechas de prueba superan el plazo predeterminado.
            await db.SaveChangesAsync();
            return new Cliente(usuario, persona, vehiculos.Select(v => v.Id).ToArray());
        }

        public async Task<int> Admin(string s) => (await Usuario("ADMIN", "adm" + s)).UsuarioId;

        public Task<bool> Tiene(int usuario, string patente) =>
            Usar(usuario, sp => sp.GetRequiredService<PermisoService>().TienePermisoAsync(usuario, patente));

        // Denegación individual aplicada por el servicio real (no hay roles personalizados: es la vía existente).
        public async Task Denegar(int admin, int persona, string patente)
        {
            var r = await Usar(admin, async sp =>
            {
                var s = sp.GetRequiredService<PermisosIndividualesService>();
                var h = (await s.ObtenerAsync(admin, persona)).Data!.Huella;
                return await s.AplicarAsync(admin, persona, new List<CambioPermiso> { new(patente, AccionPermiso.Denegar) }, Motivo, h);
            });
            Assert.True(r.Exitoso, r.Mensaje);
        }

        public async Task<(int Turnos, int Historial, int Auditorias)> Huella(int persona, int actor)
        {
            var turnos = await Escalar<int>($"SELECT COUNT(*) FROM Turnos WHERE ClienteId={persona}");
            var historial = await Escalar<int>($"SELECT COUNT(*) FROM TurnoEstados h JOIN Turnos t ON t.Id=h.TurnoId WHERE t.ClienteId={persona}");
            var auditorias = await Escalar<int>($"SELECT COUNT(*) FROM Auditorias WHERE Accion='TURNO_CREADO' AND UsuarioId={actor}");
            return (turnos, historial, auditorias);
        }

        public async Task<int?> CupoExcepcion(DateTime dia)
        {
            await using var db = Ctx();
            return await db.CuposRecepcionFecha.AsNoTracking().Where(x => x.Fecha == dia.Date)
                .Select(x => (int?)x.Cupo).SingleOrDefaultAsync();
        }

        // Aplica una excepción de cupo para el día y, pase lo que pase, deja ese día como estaba: restaura el cupo previo
        // si existía una excepción, o elimina la que creó la prueba si no la había.
        public async Task ConCupo(int admin, DateTime dia, int cupo, Func<Task> accion)
        {
            var previo = await CupoExcepcion(dia);
            var aplicado = await Usar(admin, sp => sp.GetRequiredService<RecepcionAgendaService>().GuardarAsync(admin, cupo, 30, dia));
            Assert.True(aplicado.Exitoso, aplicado.Mensaje);
            ServiceResult restaurado;
            try { await accion(); }
            finally
            {
                restaurado = await Usar(admin, sp => sp.GetRequiredService<RecepcionAgendaService>()
                    .GuardarAsync(admin, previo ?? 0, 30, dia, eliminar: previo == null));
            }
            Assert.True(restaurado.Exitoso, restaurado.Mensaje);
            Assert.Equal(previo, await CupoExcepcion(dia));
        }

        // Día futuro sin turnos ni excepción de cupo, para no depender de datos de otras pruebas ni alterarlos.
        public async Task<DateTime> DiaLibre(int desde)
        {
            await using var db = Ctx();
            for (var intento = 0; intento < 50; intento++)
            {
                var dia = DateTime.Today.AddDays(desde + Random.Shared.Next(0, 300));
                var hasta = dia.AddDays(1);
                if (!await db.Turnos.AnyAsync(t => t.FechaInicio >= dia && t.FechaInicio < hasta)
                    && !await db.CuposRecepcionFecha.AnyAsync(c => c.Fecha == dia)) return dia;
            }
            throw new InvalidOperationException("No se encontró un día libre para la prueba.");
        }

        public Task<ServiceResult> Crear(int actor, int cliente, int? vehiculo, DateTime? fecha, string motivo, bool inmediata) =>
            Usar(actor, sp => sp.GetRequiredService<TurnoService>()
                .CrearAsync(cliente, vehiculo, TipoTurno.Diagnostico, fecha, motivo, actor, null, inmediata));

        public ValueTask DisposeAsync() => Servicios.DisposeAsync();
    }

    private static string Sufijo() => Guid.NewGuid().ToString("N")[..8];

    private static DateTime Futuro(int dias, int hora = 10) => DateTime.Today.AddDays(dias).AddHours(hora);

    [SegSqlFact]
    public async Task Autorizado_AtencionInmediataCreaTurnoYPermiteRecepcionYOrden()
    {
        await using var e = await Entorno.CrearAsync(TodoElDia);
        var s = Sufijo();
        var caja = await e.Usuario("CAJA", "caja" + s);
        var cliente = await e.ClienteHabilitado(s);
        Assert.True(await e.Tiene(caja.UsuarioId, "TURNO_CREAR"));
        Assert.True(await e.Tiene(caja.UsuarioId, "INGRESO_REGISTRAR"));

        var antes = DateTime.Now;
        var r = await e.Crear(caja.UsuarioId, cliente.PersonaId, cliente.Vehiculos[0], null, "Atención inmediata autorizada", true);
        Assert.True(r.Exitoso, r.Mensaje);
        var turnoId = await e.Escalar<int>($"SELECT Id FROM Turnos WHERE ClienteId={cliente.PersonaId}");
        await using (var db = e.Ctx())
        {
            var t = await db.Turnos.AsNoTracking().SingleAsync(x => x.Id == turnoId);
            Assert.Equal(EstadoTurno.Confirmado, t.Estado);
            Assert.Equal(caja.UsuarioId, t.CreadoPorUsuarioId);
            Assert.InRange(t.FechaInicio, antes.AddSeconds(-5), DateTime.Now.AddSeconds(5)); // hora del servidor, no del cliente
        }
        Assert.Equal((1, 1, 1), await e.Huella(cliente.PersonaId, caja.UsuarioId));

        // La recepción posterior del vehículo y la generación de la OT siguen funcionando sobre ese turno.
        var ingreso = await e.Usar(caja.UsuarioId, sp => sp.GetRequiredService<IngresoVehiculoService>().RegistrarIngresoYCrearOrdenAsync(
            new RegistrarIngresoViewModel { TurnoId = turnoId, VehiculoId = cliente.Vehiculos[0], Kilometraje = 100,
                NivelCombustible = NivelCombustible.Medio, EstadoExterior = EstadoExteriorRecepcion.SinDanosVisiblesDeclarados,
                VerificadoConCliente = true }, caja.UsuarioId));
        Assert.True(ingreso.Exitoso, ingreso.Mensaje);
        Assert.Equal(1, await e.Escalar<int>($"SELECT COUNT(*) FROM OrdenesTrabajo o JOIN IngresosVehiculo i ON i.Id=o.IngresoVehiculoId WHERE i.TurnoId={turnoId}"));
        Assert.Empty(await e.Errores());
    }

    [SegSqlFact]
    public async Task UsuarioInternoConTurnoCrearEIngresoDenegado_NoPuedeRegistrarAtencionInmediata_SinEfectos()
    {
        await using var e = await Entorno.CrearAsync(TodoElDia);
        var s = Sufijo();
        var admin = await e.Admin(s);
        var caja = await e.Usuario("CAJA", "cajad" + s);
        var cliente = await e.ClienteHabilitado(s);
        await e.Denegar(admin, caja.PersonaId, "INGRESO_REGISTRAR");
        Assert.True(await e.Tiene(caja.UsuarioId, "TURNO_CREAR"));
        Assert.False(await e.Tiene(caja.UsuarioId, "INGRESO_REGISTRAR"));
        var cupoAntes = await e.Escalar<int>("SELECT COUNT(*) FROM CuposRecepcionFecha");

        var r = await e.Crear(caja.UsuarioId, cliente.PersonaId, cliente.Vehiculos[0], null, "Atención inmediata denegada", true);

        Assert.False(r.Exitoso);
        Assert.Equal("No posee permisos para registrar una atención inmediata.", r.Mensaje);
        Assert.Equal((0, 0, 0), await e.Huella(cliente.PersonaId, caja.UsuarioId));
        Assert.Equal(cupoAntes, await e.Escalar<int>("SELECT COUNT(*) FROM CuposRecepcionFecha"));

        // Con la misma identidad, la reserva ordinaria, su reprogramación y su cancelación siguen autorizadas por sus propias patentes.
        var turnoFecha = Futuro(30 + Random.Shared.Next(0, 300));
        var ok = await e.Crear(caja.UsuarioId, cliente.PersonaId, cliente.Vehiculos[0], turnoFecha, "Reserva ordinaria", false);
        Assert.True(ok.Exitoso, ok.Mensaje);
        var id = await e.Escalar<int>($"SELECT Id FROM Turnos WHERE ClienteId={cliente.PersonaId}");
        var repro = await e.Usar(caja.UsuarioId, sp => sp.GetRequiredService<TurnoService>().ReprogramarAsync(id, turnoFecha.AddDays(1).AddMinutes(30), caja.UsuarioId));
        Assert.True(repro.Exitoso, repro.Mensaje);
        var cancelado = await e.Usar(caja.UsuarioId, sp => sp.GetRequiredService<TurnoService>().CancelarAsync(id, caja.UsuarioId, "Prueba"));
        Assert.True(cancelado.Exitoso, cancelado.Mensaje);
        Assert.Equal((int)EstadoTurno.Cancelado, await e.Escalar<int>($"SELECT Estado FROM Turnos WHERE Id={id}"));
        Assert.Empty(await e.Errores());
    }

    [SegSqlFact]
    public async Task Cliente_NoPuedeSolicitarAtencionInmediata_NiPorLaOperacionInternaNiReservandoSinFecha_SinEfectos()
    {
        await using var e = await Entorno.CrearAsync(TodoElDia);
        var s = Sufijo();
        var cliente = await e.ClienteHabilitado(s);
        Assert.True(await e.Tiene(cliente.UsuarioId, "CLIENTE_TURNO_CREAR"));
        Assert.False(await e.Tiene(cliente.UsuarioId, "TURNO_CREAR"));

        // Invocación directa de la operación interna con una identidad CLIENTE.
        var directo = await e.Crear(cliente.UsuarioId, cliente.PersonaId, cliente.Vehiculos[0], null, "Intento directo", true);
        Assert.False(directo.Exitoso);

        // Reserva propia sin fecha (lo que quedaría de una petición con atencionInmediata=true): el servicio la rechaza porque
        // la reserva programada exige fecha. Alcance: sólo servicio. Que MVC descarte el campo adicional del POST a
        // Turno/CrearPropio lo cubre por contrato AtencionInmediataAutorizacionTests; la prueba HTTP extremo a extremo
        // (cliente autenticado, antiforgery válido, 400 sin efectos) queda pendiente.
        var manipulada = await e.Usar(cliente.UsuarioId, sp => sp.GetRequiredService<TurnoService>()
            .CrearPropioAsync(cliente.UsuarioId, cliente.Vehiculos[0], TipoTurno.Diagnostico, null, "Intento manipulado"));
        Assert.False(manipulada.Exitoso);
        Assert.Equal("Debe indicar una fecha para el turno programado.", manipulada.Mensaje);

        Assert.Equal((0, 0, 0), await e.Huella(cliente.PersonaId, cliente.UsuarioId));
        Assert.Empty(await e.Errores());
    }

    [SegSqlFact]
    public async Task Cliente_ReservaOrdinariaValida_CreaTurnoProgramadoPropio()
    {
        await using var e = await Entorno.CrearAsync(TodoElDia);
        var s = Sufijo();
        var cliente = await e.ClienteHabilitado(s);
        var fecha = Futuro(30 + Random.Shared.Next(0, 300));
        var r = await e.Usar(cliente.UsuarioId, sp => sp.GetRequiredService<TurnoService>()
            .CrearPropioAsync(cliente.UsuarioId, cliente.Vehiculos[0], TipoTurno.Diagnostico, fecha, "Reserva del cliente"));
        Assert.True(r.Exitoso, r.Mensaje);
        await using (var db = e.Ctx())
        {
            var t = await db.Turnos.AsNoTracking().SingleAsync(x => x.ClienteId == cliente.PersonaId);
            Assert.Equal(fecha, t.FechaInicio);
            Assert.Equal(EstadoTurno.Confirmado, t.Estado);
            Assert.Equal(cliente.UsuarioId, t.CreadoPorUsuarioId);
        }
        // Ajeno: un cliente no reserva para un vehículo que no es suyo.
        var otro = await e.ClienteHabilitado(Sufijo());
        var ajeno = await e.Usar(cliente.UsuarioId, sp => sp.GetRequiredService<TurnoService>()
            .CrearPropioAsync(cliente.UsuarioId, otro.Vehiculos[0], TipoTurno.Diagnostico, fecha.AddDays(1), "Vehículo ajeno"));
        Assert.False(ajeno.Exitoso);
        Assert.Equal(0, await e.Escalar<int>($"SELECT COUNT(*) FROM Turnos WHERE ClienteId={otro.PersonaId}"));
        Assert.Empty(await e.Errores());
    }

    [SegSqlFact]
    public async Task Cliente_ConfirmaUnServicioRenombradoAlMismoPrecio_NoReservaHastaVolverAConfirmar()
    {
        await using var e = await Entorno.CrearAsync(TodoElDia);
        var s = Sufijo();
        var cliente = await e.ClienteHabilitado(s);
        var fecha = await e.DiaLibre(30);
        var servicio = new Servicio { Nombre = "Cambio de aceite " + s, Precio = 45000m };
        await using (var db = e.Ctx()) { db.Servicios.Add(servicio); await db.SaveChangesAsync(); }
        var vista = servicio.VersionVisible();
        await using (var db = e.Ctx())
        {
            (await db.Servicios.SingleAsync(x => x.Id == servicio.Id)).Nombre = "Alineación " + s;
            await db.SaveChangesAsync();
        }
        Task<ServiceResult> Confirmar(string version) => e.Usar(cliente.UsuarioId, sp => sp.GetRequiredService<TurnoService>()
            .CrearPropioAsync(cliente.UsuarioId, cliente.Vehiculos[0], TipoTurno.Servicio, fecha.AddHours(10), "Reserva", null, servicio.Id, version));

        var primera = await Confirmar(vista);
        Assert.False(primera.Exitoso);
        Assert.Contains("Alineación " + s, primera.Mensaje);
        Assert.Equal((0, 0, 0), await e.Huella(cliente.PersonaId, cliente.UsuarioId));

        await using (var db = e.Ctx()) vista = (await db.Servicios.AsNoTracking().SingleAsync(x => x.Id == servicio.Id)).VersionVisible();
        var segunda = await Confirmar(vista);
        Assert.True(segunda.Exitoso, segunda.Mensaje);
        await using (var db = e.Ctx())
            Assert.Equal("Alineación " + s, (await db.Turnos.AsNoTracking().SingleAsync(t => t.ClienteId == cliente.PersonaId)).ServicioNombre);
        Assert.Empty(await e.Errores());
    }

    [SegSqlFact]
    public async Task AtencionInmediataAutorizada_RespetaElCupoDiario_SinEfectosAlRechazar()
    {
        await using var e = await Entorno.CrearAsync(TodoElDia);
        var s = Sufijo();
        var admin = await e.Admin(s);
        var caja = await e.Usuario("CAJA", "cajac" + s);
        var cliente = await e.ClienteHabilitado(s);
        // La atención inmediata usa la fecha del servidor: el día no se puede elegir, por eso se restaura su configuración previa.
        await e.ConCupo(admin, DateTime.Today, 0, async () =>
        {
            var r = await e.Crear(caja.UsuarioId, cliente.PersonaId, cliente.Vehiculos[0], null, "Sin cupo", true);
            Assert.False(r.Exitoso);
            Assert.Equal("No hay cupo de recepción para esa fecha.", r.Mensaje);
            Assert.Equal((0, 0, 0), await e.Huella(cliente.PersonaId, caja.UsuarioId));
        });
        Assert.Empty(await e.Errores());
    }

    [SegSqlFact]
    public async Task ReservaProgramada_RespetaLaGrillaHorariaYElCupoDelDia()
    {
        await using var e = await Entorno.CrearAsync(); // grilla predeterminada: 08:30, cada 45 minutos, 2 por franja
        var s = Sufijo();
        var admin = await e.Admin(s);
        var caja = await e.Usuario("CAJA", "cajag" + s);
        var cliente = await e.ClienteHabilitado(s);
        var dia = await e.DiaLibre(60);

        var fuera = await e.Crear(caja.UsuarioId, cliente.PersonaId, cliente.Vehiculos[0], dia.AddHours(10).AddMinutes(10), "Fuera de grilla", false);
        Assert.False(fuera.Exitoso);
        Assert.Equal((0, 0, 0), await e.Huella(cliente.PersonaId, caja.UsuarioId));

        await e.ConCupo(admin, dia, 1, async () =>
        {
            var primera = await e.Crear(caja.UsuarioId, cliente.PersonaId, cliente.Vehiculos[0], dia.AddHours(10), "Primera", false);
            Assert.True(primera.Exitoso, primera.Mensaje);
            var segunda = await e.Crear(caja.UsuarioId, cliente.PersonaId, cliente.Vehiculos[1], dia.AddHours(10), "Segunda", false);
            Assert.False(segunda.Exitoso);
            Assert.Equal("No hay cupo de recepción para esa fecha.", segunda.Mensaje);
            Assert.Equal((1, 1, 1), await e.Huella(cliente.PersonaId, caja.UsuarioId));
        });
        Assert.Empty(await e.Errores());
    }
}
