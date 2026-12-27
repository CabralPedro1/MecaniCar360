using System.Globalization;
using System.Net.Mail;
using System.Security.Claims;
using System.Text.RegularExpressions;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit;
using Xunit.Abstractions;

namespace MecaniCar360.Tests;

// Opt-in. Recorre el circuito completo contra SQL Server real: presupuesto aprobado ->
// reparacion -> factura -> pago -> entrega -> garantia, en dos escenarios (factura cobrada
// y factura bonificada al 100 %). No migra, no siembra, no repara integridad y no manda
// correo: el EmailService se reemplaza por uno que captura el mensaje en memoria.
//
//   MC360_CIRCUITO=1
//   MC360_CIRCUITO_CONNECTION="Server=...;Database=MecaniCar360_Concurrency_<GUID N>;Trusted_Connection=True;TrustServerCertificate=True;"
//
// La base no puede llamarse "MecaniCar360": el aislamiento del entorno es justamente eso.
public sealed class CircuitoFactAttribute : FactAttribute
{
    public CircuitoFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("MC360_CIRCUITO") != "1")
            Skip = "Requiere habilitacion explicita del circuito contra SQL local (MC360_CIRCUITO=1).";
    }
}

public sealed class FacturacionCircuitoSqlIntegrationTests(ITestOutputHelper output)
{
    private readonly List<string> _pasos = new();

    [CircuitoFact]
    public async Task CircuitoCompleto_PresupuestoFacturaPagoEntregaYGarantia_SQLServer()
    {
        var cs = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("MC360_CIRCUITO_CONNECTION"));
        Check(cs.DataSource.Length > 0 && cs.InitialCatalog.Length > 0 && cs.IntegratedSecurity,
            "la conexion indica servidor, base y autenticacion integrada");
        Check(!cs.InitialCatalog.Equals("MecaniCar360", StringComparison.OrdinalIgnoreCase)
            && !cs.InitialCatalog.Equals("MecaniCar360_Documentacion", StringComparison.OrdinalIgnoreCase)
            && ServidorSqlDePrueba.Permitido(cs.DataSource)
            && System.Text.RegularExpressions.Regex.IsMatch(cs.InitialCatalog, "^MecaniCar360_Concurrency_[0-9a-f]{32}$"),
            "la base es descartable (MecaniCar360_Concurrency_<GUID>) y no es la de desarrollo ni la de documentación: el circuito escribe y borra");

        var marca = "CIRC" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        var raiz = RaizDelRepositorio();
        var app = MecaniCar360.Program.CrearAplicacion(
            new[] { "--environment", "Development", "--applicationName", "MecaniCar360", "--contentRoot", raiz },
            builder =>
            {
                builder.Configuration.Sources.Clear();
                builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = cs.ConnectionString,
                    // Sin inicializador: la base ya existe, con su esquema y su linea base.
                    ["Arranque:ModoAceptacion"] = "true",
                    ["Invitaciones:UrlBase"] = "http://localhost:5190/",
                    ["BootstrapAdmin:Email"] = "circuito.local@example.invalid",
                    ["Smtp:Host"] = "invalid.example", ["Smtp:Port"] = "1",
                    ["Smtp:User"] = "circuito@example.invalid", ["Smtp:Password"] = "sin-uso",
                    ["Smtp:EnableSsl"] = "false",
                    // Grilla de recepcion abierta: el circuito que se verifica es el de
                    // facturacion, y con la grilla real (08:30-17:00, 2 turnos por franja de
                    // 45 min) la prueba dependeria de la hora en que se la corre y del cupo
                    // consumido por los escenarios anteriores. La agenda tiene sus propias
                    // pruebas: CuposRecepcionTests y HorariosRecepcionTests.
                    ["ConfiguracionTaller:HoraApertura"] = "00:00", ["ConfiguracionTaller:HoraCierre"] = "23:59",
                    ["ConfiguracionTaller:DuracionFranjaTurnoMinutos"] = "1",
                    ["ConfiguracionTaller:TurnosPorFranja"] = "8",
                    ["ConfiguracionTaller:MargenDespuesAperturaMinutos"] = "0",
                    ["ConfiguracionTaller:MargenAntesCierreMinutos"] = "0"
                });
                builder.Logging.ClearProviders();
                builder.Services.RemoveAll<EmailService>();
                builder.Services.AddSingleton<CorreoCapturado>();
                builder.Services.AddSingleton<EmailService>(sp => sp.GetRequiredService<CorreoCapturado>());
            });

        var opciones = new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(cs.ConnectionString).Options;
        var correo = app.Services.GetRequiredService<CorreoCapturado>();
        // Marcas de TODOS los datos ficticios de la corrida: se registran ANTES de cada alta para limpiarlas siempre.
        var marcas = new List<string> { marca };
        try
        {
            Check(app.Services.GetRequiredService<EstadoIntegridad>().Resultado.EsValida,
                "la integridad de la base es valida ANTES de empezar");

            // --- actores ------------------------------------------------------------
            // Administrador propio de la corrida: el circuito no depende de cuentas creadas por otras pruebas ni de la
            // instalación inicial (cuyo ADMIN queda pendiente). Se identifica con la marca y se borra con el resto.
            var adminId = await CrearAdministradorAsync(opciones, marca);
            Check(adminId > 0, $"administrador propio de la corrida, activo y creado por el fixture (usuario #{adminId})");

            var mecanicoId = await CrearMecanicoAsync(app, opciones, marca, adminId);
            var (clienteId, clienteUsuarioId) = await CrearClienteHabilitadoAsync(app, opciones, marca, adminId, correo);

            // --- escenario 1: factura cobrada, con vuelto ---------------------------
            var cobrada = await RecorrerAsync(app, opciones, marca, adminId, mecanicoId, clienteId, clienteUsuarioId,
                sufijo: "COB", tipoDescuento: TipoDescuento.SinDescuento, descuentoValor: 0m);
            cobrada = await AnularYReemitirAsync(app, opciones, cobrada, adminId);
            await CobrarAsync(app, opciones, cobrada.FacturaId, adminId);
            await EntregarYGarantizarAsync(app, opciones, cobrada, adminId, "cobrada");
            await CajaYListadosAsync(app, opciones, cobrada, adminId, marca, correo);
            await VolverPorGarantiaAsync(app, opciones, cobrada, adminId, mecanicoId, clienteId, clienteUsuarioId);
            await RecordatoriosAsync(app, opciones, clienteId);

            // --- escenario 2: bonificada al 100 % -----------------------------------
            var bonificada = await RecorrerAsync(app, opciones, marca, adminId, mecanicoId, clienteId, clienteUsuarioId,
                sufijo: "BON", tipoDescuento: TipoDescuento.Porcentual, descuentoValor: 100m);
            await using (var db = new MecaniCarContext(opciones))
            {
                var f = await db.Facturas.AsNoTracking().SingleAsync(x => x.Id == bonificada.FacturaId);
                Check(f.Subtotal == bonificada.Total && f.MontoDescuento == bonificada.Total && f.Total == 0m,
                    $"la bonificacion del 100 % deja subtotal {Moneda(f.Subtotal)}, descuento {Moneda(f.MontoDescuento)} y total {Moneda(f.Total)}");
                Check(f.DescuentoValor == 100m, "el valor de descuento guardado es el que se aplico (100)");
                Check(f.Estado == EstadoFactura.Pagada, "la factura sin saldo nace Pagada, sin registrar pago");
                Check(!await db.Pagos.AnyAsync(p => p.FacturaId == f.Id), "y sin ningun pago asociado");
            }
            await EntregarYGarantizarAsync(app, opciones, bonificada, adminId, "bonificada al 100 %");

            // --- rechazos de la segunda revision ------------------------------------
            await RechazosAsync(app, opciones, marca, adminId, mecanicoId, clienteId, clienteUsuarioId);

            // Opt-in (base descartable ya verificada): deja presupuestos ENVIADOS y sin decidir del mismo cliente ficticio,
            // para probar en el navegador la decision del CLIENTE (la clave es la ficticia de este mismo archivo).
            var ordenAjena = 0;
            if (Environment.GetEnvironmentVariable("MC360_CIRCUITO_PENDIENTES") == "1")
                foreach (var suf in new[] { "PA", "PB", "PC" })
                {
                    var (ordenPend, _) = await AbrirOrdenAsync(app, opciones, marca, adminId, mecanicoId, clienteId, suf);
                    await PresupuestarSinDecidirAsync(app, opciones, ordenPend, adminId);
                    ordenAjena = ordenPend;
                    output.WriteLine($"PENDIENTE orden={ordenPend} usuario={marca.ToLowerInvariant()}");
                }

            // Otro CLIENTE habilitado NO puede decidir presupuestos ajenos (ownership en el servicio), y el estado no cambia.
            if (Environment.GetEnvironmentVariable("MC360_CIRCUITO_PENDIENTES") == "1")
            {
                var marca2 = "CIRX" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
                marcas.Add(marca2);
                var (_, otroUsuarioId) = await CrearClienteHabilitadoAsync(app, opciones, marca2, adminId, correo);
                int versionAjena;
                await using (var db = new MecaniCarContext(opciones))
                    versionAjena = await db.PresupuestoVersiones.AsNoTracking()
                        .Where(v => v.Presupuesto.OrdenTrabajoId == ordenAjena)
                        .OrderByDescending(v => v.Id).Select(v => v.Id).FirstAsync();
                var apr = await Usar<PresupuestoService, ServiceResult<PresupuestoOperacion>>(app, s => s.AprobarAsync(versionAjena, otroUsuarioId), otroUsuarioId);
                var rech = await Usar<PresupuestoService, ServiceResult<PresupuestoOperacion>>(app, s => s.RechazarAsync(versionAjena, otroUsuarioId, "ajeno"), otroUsuarioId);
                Check(!apr.Exitoso && !rech.Exitoso, $"otro cliente no puede aprobar ni rechazar la version ajena #{versionAjena}: {apr.Mensaje} | {rech.Mensaje}");
                await using var db2 = new MecaniCarContext(opciones);
                var estadoAjeno = await db2.PresupuestoVersiones.AsNoTracking().Where(v => v.Id == versionAjena).Select(v => v.Presupuesto.Estado).SingleAsync();
                Check(estadoAjeno == EstadoPresupuesto.Pendiente, $"la version ajena sigue sin decidir ({estadoAjeno})");
            }

            Check(app.Services.GetRequiredService<EstadoIntegridad>().Resultado.EsValida,
                "la integridad sigue valida al terminar el recorrido");
        }
        finally
        {
            // Opt-in explícito (sólo base descartable, ya verificada arriba): conservar los datos ficticios para inspección en el navegador.
            if (Environment.GetEnvironmentVariable("MC360_CIRCUITO_CONSERVAR") != "1")
            {
                // Se limpia cada marca aunque falle la anterior; si algo queda, la corrida lo informa.
                var fallos = new List<Exception>();
                foreach (var m in marcas)
                    try { await LimpiarAsync(opciones, m); } catch (Exception ex) { fallos.Add(ex); }
                await using (var verificacion = new MecaniCarContext(opciones))
                    foreach (var m in marcas)
                        Check(!await verificacion.Personas.AnyAsync(p => p.Apellido == m)
                            && !await verificacion.Usuarios.AnyAsync(u => u.Persona.Apellido == m)
                            && !await verificacion.InvitacionesCliente.AnyAsync(i => i.Persona.Apellido == m),
                            $"no quedan personas, cuentas ni invitaciones de la marca {m}");
                if (fallos.Count > 0) throw new AggregateException(fallos);
            }
            await using var db = new MecaniCarContext(opciones);
            var integridad = await new IntegridadService(db).VerificarAsync();
            Check(integridad.EsValida, "la integridad es valida DESPUES de borrar los datos de prueba");
            foreach (var paso in _pasos) output.WriteLine(paso);
            await app.DisposeAsync();
        }
    }

    // =====================================================================
    // ACTORES
    // =====================================================================

    private static async Task<int> CrearAdministradorAsync(DbContextOptions<MecaniCarContext> opciones, string marca)
    {
        await using var db = new MecaniCarContext(opciones);
        var persona = new Persona
        {
            Nombre = "Administrador", Apellido = marca, Dni = Dni(marca, 0), Telefono = "1123456789",
            Email = $"{marca}.admin@example.invalid", Activo = true
        };
        persona.Roles.Add(new PersonaRol { Rol = await db.Roles.SingleAsync(r => r.Nombre == "ADMIN"), FechaAlta = DateTime.Now });
        var usuario = new Usuario
        {
            Persona = persona, Username = marca.ToLowerInvariant() + "adm", EmailLogin = $"{marca}.admin@example.invalid",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Fixture!9a" + Guid.NewGuid().ToString("N")),
            Activo = true, PrimerLogin = false, FechaCreacion = DateTime.Now
        };
        db.Usuarios.Add(usuario);
        await db.SaveChangesAsync();
        return usuario.Id;
    }

    private async Task<int> CrearMecanicoAsync(WebApplication app, DbContextOptions<MecaniCarContext> opciones,
        string marca, int adminId)
    {
        // El alta de personal es el unico camino que otorga el primer rol interno: la
        // administracion de roles exige que la persona ya tenga uno (PersonalAdministrable).
        int rolMecanico;
        await using (var db = new MecaniCarContext(opciones))
            rolMecanico = await db.Roles.AsNoTracking().Where(r => r.Nombre == "MECANICO").Select(r => r.Id).SingleAsync();

        var alta = await Usar<AltaPersonalService, ServiceResult>(app, s => s.CrearAsync(new NuevoPersonalViewModel
        {
            Nombre = "Mecanico", Apellido = marca, Dni = Dni(marca, 1), Telefono = "1123456789",
            Email = $"{marca}.mecanico@example.invalid", Username = marca.ToLowerInvariant() + "mec",
            EmailLogin = $"{marca}.mecanico@example.invalid", RolId = rolMecanico
        }, adminId), adminId);
        Check(alta.Exitoso, $"alta del mecanico con rol MECANICO: {alta.Mensaje}");

        int personaId;
        await using (var db = new MecaniCarContext(opciones))
            personaId = await db.Personas.AsNoTracking().Where(p => p.Dni == Dni(marca, 1)).Select(p => p.Id).SingleAsync();
        Check(personaId > 0, $"el mecanico es la persona #{personaId}");
        return personaId;
    }

    private async Task<(int PersonaId, int UsuarioId)> CrearClienteHabilitadoAsync(WebApplication app,
        DbContextOptions<MecaniCarContext> opciones, string marca, int adminId, CorreoCapturado correo)
    {
        var email = $"{marca}.cliente@example.invalid";
        var alta = await Usar<AltaClienteService, ServiceResult<ClienteOperativoViewModel>>(app,
            s => s.CrearAsync(new NuevoClienteViewModel
            {
                Nombre = "Cliente", Apellido = marca, Dni = Dni(marca, 2),
                Telefono = "1123456780", Email = email
            }, adminId), adminId);
        Check(alta.Exitoso && alta.Data != null, $"alta del cliente: {alta.Mensaje}");
        var personaId = alta.Data!.Id;

        var invitacion = await Usar<InvitacionClienteService, ServiceResult>(app, s => s.EmitirAsync(personaId, adminId), adminId);
        Check(invitacion.Exitoso, $"invitacion emitida al cliente: {invitacion.Mensaje}");
        Check(correo.Tokens.TryGetValue(email, out var token) && token!.Length == 43,
            "el token de activacion llego en el correo (capturado en memoria, nunca por SMTP)");

        var activacion = await Usar<InvitacionClienteService, ServiceResult>(app, s => s.ActivarAsync(new ActivarClienteViewModel
        {
            Token = correo.Tokens[email], Username = marca.ToLowerInvariant(),
            Password = "Circuito!9a" + marca, ConfirmarPassword = "Circuito!9a" + marca,
            Nombre = "Cliente", Apellido = marca, Dni = Dni(marca, 2), Telefono = "1123456780"
        }));
        Check(activacion.Exitoso, $"el cliente activo su cuenta: {activacion.Mensaje}");

        int usuarioId;
        await using (var db = new MecaniCarContext(opciones))
            usuarioId = await db.Usuarios.AsNoTracking().Where(u => u.PersonaId == personaId).Select(u => u.Id).SingleAsync();

        var habilitado = await Usar<ClienteHabilitadoService, bool>(app, s => s.EstaHabilitadoAsync(personaId), adminId);
        Check(habilitado, $"el cliente queda habilitado para decidir presupuestos (usuario #{usuarioId})");
        return (personaId, usuarioId);
    }

    // =====================================================================
    // RECORRIDO
    // =====================================================================

    private sealed record Recorrido(int OrdenId, int FacturaId, decimal Total, int VehiculoId);

    private async Task<Recorrido> RecorrerAsync(WebApplication app, DbContextOptions<MecaniCarContext> opciones,
        string marca, int adminId, int mecanicoId, int clienteId, int clienteUsuarioId,
        string sufijo, TipoDescuento tipoDescuento, decimal descuentoValor)
    {
        output.WriteLine($"--- escenario {sufijo} ---");
        var (ordenId, vehiculoId) = await AbrirOrdenAsync(app, opciones, marca, adminId, mecanicoId, clienteId, sufijo);
        var total = await PresupuestarYAprobarAsync(app, opciones, ordenId, adminId, clienteUsuarioId);

        var reparacion = await Usar<OrdenTrabajoService, ServiceResult>(app, s => s.IniciarReparacionAsync(ordenId, adminId), adminId);
        Check(reparacion.Exitoso, $"[{sufijo}] reparacion iniciada: {reparacion.Mensaje}");
        var fin = await Usar<OrdenTrabajoService, ServiceResult>(app, s => s.FinalizarAsync(ordenId, adminId, 2), adminId);
        Check(fin.Exitoso, $"[{sufijo}] orden finalizada: {fin.Mensaje}");

        var factura = await Usar<FacturaService, ServiceResult<Factura>>(app,
            s => s.EmitirAsync(ordenId, adminId, tipoDescuento, descuentoValor), adminId);
        Check(factura.Exitoso && factura.Data != null, $"[{sufijo}] factura emitida: {factura.Mensaje}");
        Check(factura.Data!.Subtotal == total, $"[{sufijo}] el subtotal facturado es el del presupuesto aprobado ({Moneda(total)})");
        return new Recorrido(ordenId, factura.Data.Id, total, vehiculoId);
    }

    private async Task<(int OrdenId, int VehiculoId)> AbrirOrdenAsync(WebApplication app,
        DbContextOptions<MecaniCarContext> opciones, string marca, int adminId, int mecanicoId, int clienteId, string sufijo)
    {
        // Formato Mercosur válido (AA123BB), aleatorio como en los demás escenarios SQL.
        var patente = "ZW" + Random.Shared.Next(100, 1000) + (char)('A' + Random.Shared.Next(26)) + (char)('A' + Random.Shared.Next(26));
        int marcaId, modeloId;
        await using (var db = new MecaniCarContext(opciones))
        {
            modeloId = await db.Modelos.AsNoTracking().OrderBy(m => m.Id).Select(m => m.Id).FirstAsync();
            marcaId = await db.Modelos.AsNoTracking().Where(m => m.Id == modeloId).Select(m => m.MarcaId).FirstAsync();
        }
        var vehiculo = new Vehiculo { Patente = patente, MarcaId = marcaId, ModeloId = modeloId, Anio = 2015, Color = "Gris" };
        var altaVehiculo = await Usar<DominioVehicularService, ServiceResult>(app,
            s => s.CrearVehiculoAsync(clienteId, vehiculo, adminId), adminId);
        Check(altaVehiculo.Exitoso, $"[{sufijo}] vehiculo {patente} registrado a nombre del cliente: {altaVehiculo.Mensaje}");

        int vehiculoId;
        await using (var db = new MecaniCarContext(opciones))
            vehiculoId = await db.Vehiculos.AsNoTracking().Where(v => v.Patente == patente).Select(v => v.Id).SingleAsync();

        // La atención inmediata usa la hora real y la grilla del circuito termina en 23:59:00: se evita el último minuto del día.
        if (DateTime.Now.TimeOfDay >= new TimeSpan(23, 58, 45))
            await Task.Delay(DateTime.Today.AddDays(1).AddSeconds(2) - DateTime.Now);
        var turno = await Usar<TurnoService, ServiceResult>(app, s => s.CrearAsync(clienteId, vehiculoId,
            TipoTurno.Diagnostico, null, $"Circuito {sufijo}", adminId, null, true), adminId);
        Check(turno.Exitoso, $"[{sufijo}] turno creado (atencion inmediata): {turno.Mensaje}");

        int turnoId;
        await using (var db = new MecaniCarContext(opciones))
            turnoId = await db.Turnos.AsNoTracking().Where(t => t.VehiculoId == vehiculoId)
                .OrderByDescending(t => t.Id).Select(t => t.Id).FirstAsync();

        var ingreso = await Usar<IngresoVehiculoService, ServiceResult<OrdenTrabajo>>(app,
            s => s.RegistrarIngresoYCrearOrdenAsync(new RegistrarIngresoViewModel
            {
                TurnoId = turnoId, VehiculoId = vehiculoId, Kilometraje = 120_000,
                NivelCombustible = MecaniCar360.Models.Enums.NivelCombustible.Medio,
                EstadoExterior = EstadoExteriorRecepcion.SinDanosVisiblesDeclarados,
                AccesoriosSeleccionados = new() { AccesoriosRecepcion.RuedaDeAuxilio },
                VerificadoConCliente = true
            }, adminId), adminId);
        Check(ingreso.Exitoso && ingreso.Data != null, $"[{sufijo}] ingreso registrado y orden creada: {ingreso.Mensaje}");
        var ordenId = ingreso.Data!.Id;

        var asignacion = await Usar<OrdenTrabajoService, ServiceResult>(app,
            s => s.AsignarMecanicoAsync(ordenId, mecanicoId, adminId), adminId);
        Check(asignacion.Exitoso, $"[{sufijo}] mecanico asignado a la orden #{ordenId}: {asignacion.Mensaje}");

        var diagnostico = await Usar<DiagnosticoService, ServiceResult>(app, s => s.IniciarAsync(ordenId, adminId), adminId);
        Check(diagnostico.Exitoso, $"[{sufijo}] diagnostico iniciado: {diagnostico.Mensaje}");
        // El presupuesto exige un diagnostico con contenido.
        var guardado = await Usar<DiagnosticoService, ServiceResult>(app, s => s.GuardarAsync(ordenId, adminId,
            "Ruido en el tren delantero; se verifica y se presupuesta la reparacion.", null), adminId);
        Check(guardado.Exitoso, $"[{sufijo}] diagnostico registrado: {guardado.Mensaje}");
        return (ordenId, vehiculoId);
    }

    private async Task<decimal> PresupuestarYAprobarAsync(WebApplication app, DbContextOptions<MecaniCarContext> opciones,
        int ordenId, int adminId, int clienteUsuarioId)
    {
        var creado = await Usar<PresupuestoService, ServiceResult<PresupuestoOperacion>>(app,
            s => s.CrearAsync(ordenId, adminId), adminId);
        Check(creado.Exitoso, $"presupuesto creado: {creado.Mensaje}");

        int presupuestoId;
        await using (var db = new MecaniCarContext(opciones))
            presupuestoId = await db.Presupuestos.AsNoTracking().Where(p => p.OrdenTrabajoId == ordenId).Select(p => p.Id).SingleAsync();

        // Mano de obra solamente: el circuito que se verifica es el de facturacion, no el
        // consumo de stock, que tiene sus propias pruebas.
        var item1 = await Usar<PresupuestoService, ServiceResult<PresupuestoOperacion>>(app,
            s => s.AgregarItemAsync(presupuestoId, adminId, "Mano de obra de reparacion", 2, 15_000.50m, null), adminId);
        Check(item1.Exitoso, $"renglon de mano de obra agregado: {item1.Mensaje}");
        var item2 = await Usar<PresupuestoService, ServiceResult<PresupuestoOperacion>>(app,
            s => s.AgregarItemAsync(presupuestoId, adminId, "Revision final", 1, 4_999.50m, null), adminId);
        Check(item2.Exitoso, $"segundo renglon agregado: {item2.Mensaje}");

        var enviado = await Usar<PresupuestoService, ServiceResult<PresupuestoOperacion>>(app,
            s => s.EnviarAprobacionAsync(presupuestoId, adminId, null), adminId);
        Check(enviado.Exitoso, $"presupuesto enviado al cliente: {enviado.Mensaje}");

        int versionId; decimal total;
        await using (var db = new MecaniCarContext(opciones))
        {
            var version = await db.PresupuestoVersiones.AsNoTracking()
                .Where(v => v.PresupuestoId == presupuestoId).OrderByDescending(v => v.NumeroVersion).FirstAsync();
            versionId = version.Id; total = version.Total;
        }

        var aprobado = await Usar<PresupuestoService, ServiceResult<PresupuestoOperacion>>(app,
            s => s.AprobarAsync(versionId, clienteUsuarioId), clienteUsuarioId);
        Check(aprobado.Exitoso, $"el CLIENTE aprobo la version #{versionId} por {Moneda(total)}: {aprobado.Mensaje}");
        return total;
    }

    private async Task PresupuestarSinDecidirAsync(WebApplication app, DbContextOptions<MecaniCarContext> opciones, int ordenId, int adminId)
    {
        var creado = await Usar<PresupuestoService, ServiceResult<PresupuestoOperacion>>(app, s => s.CrearAsync(ordenId, adminId), adminId);
        Check(creado.Exitoso, $"presupuesto pendiente creado: {creado.Mensaje}");
        int presupuestoId;
        await using (var db = new MecaniCarContext(opciones))
            presupuestoId = await db.Presupuestos.AsNoTracking().Where(p => p.OrdenTrabajoId == ordenId).Select(p => p.Id).SingleAsync();
        var item = await Usar<PresupuestoService, ServiceResult<PresupuestoOperacion>>(app,
            s => s.AgregarItemAsync(presupuestoId, adminId, "Mano de obra pendiente", 1, 1000m + ordenId, null), adminId);
        Check(item.Exitoso, $"renglon agregado: {item.Mensaje}");
        var enviado = await Usar<PresupuestoService, ServiceResult<PresupuestoOperacion>>(app, s => s.EnviarAprobacionAsync(presupuestoId, adminId, null), adminId);
        Check(enviado.Exitoso, $"presupuesto enviado sin decidir: {enviado.Mensaje}");
    }

    private async Task CobrarAsync(WebApplication app, DbContextOptions<MecaniCarContext> opciones, int facturaId, int adminId)
    {
        decimal saldo;
        await using (var db = new MecaniCarContext(opciones))
            saldo = await db.Facturas.AsNoTracking().Where(f => f.Id == facturaId).Select(f => f.Total).SingleAsync();

        var paga = decimal.Ceiling(saldo / 1000m) * 1000m;   // paga con billetes: hay vuelto
        var pago = await Usar<FacturaService, ServiceResult<Factura>>(app,
            s => s.RegistrarPagoAsync(facturaId, saldo, MetodoPago.Efectivo, adminId, saldo, paga), adminId);
        Check(pago.Exitoso, $"pago en efectivo de {Moneda(saldo)} abonando {Moneda(paga)}: {pago.Mensaje}");

        await using (var db = new MecaniCarContext(opciones))
        {
            var registrado = await db.Pagos.AsNoTracking().SingleAsync(p => p.FacturaId == facturaId);
            Check(registrado.PagaCon == paga && registrado.Cambio == paga - saldo,
                $"el vuelto guardado es exacto: {Moneda(registrado.Cambio ?? -1m)}");
            var factura = await db.Facturas.AsNoTracking().SingleAsync(f => f.Id == facturaId);
            Check(factura.Estado == EstadoFactura.Pagada, "la factura queda Pagada");
        }
    }

    private async Task EntregarYGarantizarAsync(WebApplication app, DbContextOptions<MecaniCarContext> opciones,
        Recorrido recorrido, int adminId, string etiqueta)
    {
        var entrega = await Usar<OrdenTrabajoService, ServiceResult>(app, s => s.EntregarAsync(recorrido.OrdenId, adminId), adminId);
        Check(entrega.Exitoso, $"[{etiqueta}] vehiculo entregado: {entrega.Mensaje}");

        List<int> items;
        await using (var db = new MecaniCarContext(opciones))
            items = await db.FacturaItems.AsNoTracking().Where(i => i.FacturaId == recorrido.FacturaId)
                .Select(i => i.Id).ToListAsync();
        Check(items.Count == 2, $"[{etiqueta}] la factura tiene los dos renglones del presupuesto");

        var preparar = await Usar<GarantiaService, ServiceResult<CrearGarantiaViewModel>>(app,
            s => s.ObtenerParaCrearAsync(recorrido.OrdenId, adminId), adminId);
        Check(preparar.Exitoso, $"[{etiqueta}] la pantalla de garantia esta disponible: {preparar.Mensaje}");

        var garantia = await Usar<GarantiaService, ServiceResult<Garantia>>(app,
            s => s.CrearAsync(recorrido.OrdenId, adminId,
                items.Select(id => new GarantiaItemDto { FacturaItemId = id, MesesGarantia = 6 }).ToList()), adminId);
        Check(garantia.Exitoso && garantia.Data != null, $"[{etiqueta}] garantia creada sobre la reparacion: {garantia.Mensaje}");
    }

    // =====================================================================
    // ANULACIONES, GARANTIA USADA Y RECORDATORIOS
    // =====================================================================

    private async Task<Recorrido> AnularYReemitirAsync(WebApplication app, DbContextOptions<MecaniCarContext> opciones,
        Recorrido recorrido, int adminId)
    {
        var (orden, facturaId) = (recorrido.OrdenId, recorrido.FacturaId);
        var pago = await Usar<FacturaService, ServiceResult<Factura>>(app,
            s => s.RegistrarPagoAsync(facturaId, recorrido.Total, MetodoPago.Transferencia, adminId, recorrido.Total, 0m), adminId);
        Check(pago.Exitoso, $"[anular] pago cargado con el medio equivocado: {pago.Mensaje}");
        int pagoId;
        await using (var db = new MecaniCarContext(opciones))
            pagoId = await db.Pagos.AsNoTracking().Where(p => p.FacturaId == facturaId).Select(p => p.Id).SingleAsync();

        var conPagos = await Usar<FacturaService, ServiceResult>(app, s => s.AnularFacturaAsync(facturaId, "Factura con pagos", adminId), adminId);
        Check(!conPagos.Exitoso, $"[anular] una factura con pagos no se anula: {conPagos.Mensaje}");
        var sinMotivo = await Usar<FacturaService, ServiceResult>(app, s => s.AnularPagoAsync(facturaId, pagoId, " ", adminId), adminId);
        Check(!sinMotivo.Exitoso, $"[anular] sin motivo no se anula: {sinMotivo.Mensaje}");

        var anulado = await Usar<FacturaService, ServiceResult>(app, s => s.AnularPagoAsync(facturaId, pagoId, "Era en efectivo", adminId), adminId);
        Check(anulado.Exitoso, $"[anular] pago anulado: {anulado.Mensaje}");
        await using (var db = new MecaniCarContext(opciones))
        {
            Check((await db.Facturas.AsNoTracking().SingleAsync(f => f.Id == facturaId)).Estado == EstadoFactura.Emitida, "[anular] la factura vuelve a tener saldo");
            Check((await db.Pagos.AsNoTracking().SingleAsync(p => p.Id == pagoId)).Estado == EstadoPago.Anulado, "[anular] el pago se conserva como anulado");
        }
        var repetido = await Usar<FacturaService, ServiceResult>(app, s => s.AnularPagoAsync(facturaId, pagoId, "Otra vez", adminId), adminId);
        Check(!repetido.Exitoso, $"[anular] un pago no se anula dos veces: {repetido.Mensaje}");

        var factura = await Usar<FacturaService, ServiceResult>(app, s => s.AnularFacturaAsync(facturaId, "Faltaba el descuento", adminId), adminId);
        Check(factura.Exitoso, $"[anular] factura anulada: {factura.Mensaje}");
        await using (var db = new MecaniCarContext(opciones))
        {
            Check(!await db.Facturas.AnyAsync(f => f.OrdenTrabajoId == orden), "[anular] la orden queda sin factura vigente");
            Check(await db.Facturas.IgnoreQueryFilters().AnyAsync(f => f.Id == facturaId && f.Estado == EstadoFactura.Anulada), "[anular] la factura anulada se conserva");
            Check(await db.AnulacionesCobro.IgnoreQueryFilters().CountAsync(a => a.FacturaId == facturaId) == 2, "[anular] quedan los dos motivos registrados");
        }
        var consulta = await Usar<FacturaService, ServiceResult<Factura>>(app, s => s.ObtenerPorIdAsync(facturaId, adminId), adminId);
        Check(consulta.Exitoso && consulta.Data!.Anulaciones.Count == 2, "[anular] y se puede consultar con sus motivos");
        var cobroTardio = await Usar<FacturaService, ServiceResult<Factura>>(app,
            s => s.RegistrarPagoAsync(facturaId, 100m, MetodoPago.Efectivo, adminId, recorrido.Total, 0m), adminId);
        Check(!cobroTardio.Exitoso, $"[anular] una factura anulada no admite pagos: {cobroTardio.Mensaje}");

        var nueva = await Usar<FacturaService, ServiceResult<Factura>>(app, s => s.EmitirAsync(orden, adminId), adminId);
        Check(nueva.Exitoso && nueva.Data!.Id != facturaId, $"[anular] la orden se vuelve a facturar: {nueva.Mensaje}");
        return recorrido with { FacturaId = nueva.Data!.Id };
    }

    private async Task VolverPorGarantiaAsync(WebApplication app, DbContextOptions<MecaniCarContext> opciones, Recorrido anterior,
        int adminId, int mecanicoId, int clienteId, int clienteUsuarioId)
    {
        var entregada = await Usar<FacturaService, ServiceResult>(app, s => s.AnularFacturaAsync(anterior.FacturaId, "Ya entregado", adminId), adminId);
        Check(!entregada.Exitoso, $"[garantia] con el vehiculo entregado no se anula la factura: {entregada.Mensaje}");

        if (DateTime.Now.TimeOfDay >= new TimeSpan(23, 58, 45))
            await Task.Delay(DateTime.Today.AddDays(1).AddSeconds(2) - DateTime.Now);
        var alta = await Usar<TurnoService, ServiceResult>(app, s => s.CrearAsync(clienteId, anterior.VehiculoId,
            TipoTurno.Diagnostico, null, "Vuelve por garantia", adminId, null, true), adminId);
        Check(alta.Exitoso, $"[garantia] turno del mismo vehiculo: {alta.Mensaje}");
        int turnoId, garantiaId, itemId;
        await using (var db = new MecaniCarContext(opciones))
        {
            turnoId = await db.Turnos.AsNoTracking().Where(t => t.VehiculoId == anterior.VehiculoId).OrderByDescending(t => t.Id).Select(t => t.Id).FirstAsync();
            garantiaId = await db.Garantias.AsNoTracking().Where(g => g.OrdenTrabajoId == anterior.OrdenId).Select(g => g.Id).SingleAsync();
            itemId = await db.GarantiaItems.AsNoTracking().Where(i => i.GarantiaId == garantiaId).OrderBy(i => i.Id).Select(i => i.Id).FirstAsync();
        }
        var pantalla = await Usar<IngresoVehiculoService, ServiceResult<RegistrarIngresoViewModel>>(app, s => s.PrepararRegistroAsync(turnoId, adminId), adminId);
        Check(pantalla.Exitoso && pantalla.Data!.Garantias.Any(g => g.Id == garantiaId && g.Items.Count == 2), "[garantia] la recepcion ofrece la garantia vigente");

        RegistrarIngresoViewModel Datos(int garantia) => new()
        {
            TurnoId = turnoId, VehiculoId = anterior.VehiculoId, Kilometraje = 121_000, GarantiaId = garantia,
            NivelCombustible = MecaniCar360.Models.Enums.NivelCombustible.Medio, EstadoExterior = EstadoExteriorRecepcion.SinDanosVisiblesDeclarados,
            VerificadoConCliente = true
        };
        var ajena = await Usar<IngresoVehiculoService, ServiceResult<OrdenTrabajo>>(app, s => s.RegistrarIngresoYCrearOrdenAsync(Datos(garantiaId + 100_000), adminId), adminId);
        Check(!ajena.Exitoso, $"[garantia] una garantia ajena se rechaza: {ajena.Mensaje}");
        var ingreso = await Usar<IngresoVehiculoService, ServiceResult<OrdenTrabajo>>(app, s => s.RegistrarIngresoYCrearOrdenAsync(Datos(garantiaId), adminId), adminId);
        Check(ingreso.Exitoso, $"[garantia] ingreso con la garantia: {ingreso.Mensaje}");
        var ordenId = ingreso.Data!.Id;
        Check((await Usar<OrdenTrabajoService, ServiceResult>(app, s => s.AsignarMecanicoAsync(ordenId, mecanicoId, adminId), adminId)).Exitoso, "[garantia] mecanico asignado");
        Check((await Usar<DiagnosticoService, ServiceResult>(app, s => s.IniciarAsync(ordenId, adminId), adminId)).Exitoso, "[garantia] diagnostico iniciado");
        Check((await Usar<DiagnosticoService, ServiceResult>(app, s => s.GuardarAsync(ordenId, adminId, "Misma falla.", null), adminId)).Exitoso, "[garantia] diagnostico registrado");

        Check((await Usar<PresupuestoService, ServiceResult<PresupuestoOperacion>>(app, s => s.CrearAsync(ordenId, adminId), adminId)).Exitoso, "[garantia] presupuesto creado");
        int presupuestoId;
        await using (var db = new MecaniCarContext(opciones))
            presupuestoId = await db.Presupuestos.AsNoTracking().Where(p => p.OrdenTrabajoId == ordenId).Select(p => p.Id).SingleAsync();
        var noCubierto = await Usar<PresupuestoService, ServiceResult<PresupuestoOperacion>>(app,
            s => s.AgregarItemAsync(presupuestoId, adminId, "Otro trabajo", 1, 0m, null, itemId + 100_000), adminId);
        Check(!noCubierto.Exitoso, $"[garantia] un item no cubierto no va sin cargo: {noCubierto.Mensaje}");
        var cubierto = await Usar<PresupuestoService, ServiceResult<PresupuestoOperacion>>(app,
            s => s.AgregarItemAsync(presupuestoId, adminId, "Rehacer la reparacion", 1, 5_000m, null, itemId), adminId);
        Check(cubierto.Exitoso, $"[garantia] item cubierto agregado: {cubierto.Mensaje}");
        Check((await Usar<PresupuestoService, ServiceResult<PresupuestoOperacion>>(app, s => s.EnviarAprobacionAsync(presupuestoId, adminId, null), adminId)).Exitoso, "[garantia] presupuesto enviado");
        int versionId;
        await using (var db = new MecaniCarContext(opciones))
        {
            var version = await db.PresupuestoVersiones.AsNoTracking().SingleAsync(v => v.PresupuestoId == presupuestoId);
            Check(version.Total == 0m, "[garantia] el precio enviado se ignora: el total es 0");
            versionId = version.Id;
        }
        Check((await Usar<PresupuestoService, ServiceResult<PresupuestoOperacion>>(app, s => s.AprobarAsync(versionId, clienteUsuarioId), clienteUsuarioId)).Exitoso, "[garantia] el cliente lo aprueba");
        Check((await Usar<OrdenTrabajoService, ServiceResult>(app, s => s.IniciarReparacionAsync(ordenId, adminId), adminId)).Exitoso, "[garantia] reparacion iniciada");
        Check((await Usar<OrdenTrabajoService, ServiceResult>(app, s => s.FinalizarAsync(ordenId, adminId, 1), adminId)).Exitoso, "[garantia] orden finalizada");
        var factura = await Usar<FacturaService, ServiceResult<Factura>>(app, s => s.EmitirAsync(ordenId, adminId), adminId);
        Check(factura.Exitoso && factura.Data!.Total == 0m && factura.Data.Estado == EstadoFactura.Pagada, $"[garantia] factura en 0, ya saldada: {factura.Mensaje}");
        var entrega = await Usar<OrdenTrabajoService, ServiceResult>(app, s => s.EntregarAsync(ordenId, adminId), adminId);
        Check(entrega.Exitoso, $"[garantia] vehiculo entregado sin cobrar: {entrega.Mensaje}");
    }

    private async Task CajaYListadosAsync(WebApplication app, DbContextOptions<MecaniCarContext> opciones, Recorrido recorrido,
        int adminId, string marca, CorreoCapturado correo)
    {
        var caja = (await Usar<CajaService, ServiceResult<CajaViewModel>>(app, s => s.ConsultarAsync(adminId), adminId)).Data!;
        Check(caja.Total == recorrido.Total && caja.Neto(MetodoPago.Efectivo) == recorrido.Total && caja.CantidadPagos == 1,
            "[caja] cuenta el pago vigente y no el anulado del mismo periodo");
        var cambio = await Usar<CajaService, ServiceResult>(app, s => s.CerrarAsync(adminId, 1_000m, 0m, caja.Total + 1m, null), adminId);
        Check(!cambio.Exitoso, $"[caja] si los totales cambiaron no se cierra: {cambio.Mensaje}");
        var sinExplicar = await Usar<CajaService, ServiceResult>(app, s => s.CerrarAsync(adminId, 1_000m, caja.Total, caja.Total, null), adminId);
        Check(!sinExplicar.Exitoso, $"[caja] una diferencia exige explicacion: {sinExplicar.Mensaje}");
        var cierre = await Usar<CajaService, ServiceResult>(app, s => s.CerrarAsync(adminId, 1_000m, caja.Total + 1_000m, caja.Total, null), adminId);
        Check(cierre.Exitoso, $"[caja] cierre sin diferencias: {cierre.Mensaje}");
        var despues = (await Usar<CajaService, ServiceResult<CajaViewModel>>(app, s => s.ConsultarAsync(adminId), adminId)).Data!;
        Check(despues.Total == 0m && despues.FondoSugerido == 1_000m && despues.Cierres.Items[0].Diferencia == 0m, "[caja] el periodo siguiente empieza en cero");

        string patente;
        await using (var db = new MecaniCarContext(opciones))
            patente = await db.Vehiculos.AsNoTracking().Where(v => v.Id == recorrido.VehiculoId).Select(v => v.Patente).SingleAsync();
        var facturas = (await Usar<FacturaService, ServiceResult<Pagina<Factura>>>(app, s => s.ListarAsync(adminId, $"{marca} {patente}"), adminId)).Data!;
        Check(facturas.Total == 2 && facturas.Items.Any(f => f.Estado == EstadoFactura.Anulada), "[listados] facturas por cliente y patente, incluida la anulada");
        var ordenes = (await Usar<OrdenTrabajoService, ServiceResult<Pagina<OrdenTrabajo>>>(app, s => s.ObtenerPaginaAsync(adminId, patente, "cerradas", 9), adminId)).Data!;
        Check(ordenes.Items.Single().Id == recorrido.OrdenId && ordenes.Numero == 1, "[listados] orden cerrada por patente; una pagina inexistente muestra la ultima");
        Check((await Usar<OrdenTrabajoService, ServiceResult<Pagina<OrdenTrabajo>>>(app, s => s.ObtenerPaginaAsync(adminId, patente, "activas", 1), adminId)).Data!.Total == 0, "[listados] y no figura entre las activas");
        var vehiculos = (await Usar<VehiculoService, ServiceResult<Pagina<Vehiculo>>>(app, s => s.ObtenerPaginaAsync(adminId, $"{patente} {marca}", 1), adminId)).Data!;
        Check(vehiculos.Items.Single().Id == recorrido.VehiculoId, "[listados] vehiculo por patente y titular");
        Check((await Usar<StockService, ServiceResult<Pagina<MovimientoStock>>>(app, s => s.ObtenerMovimientosAsync(adminId, "pastilla 12"), adminId)).Exitoso, "[listados] movimientos de stock");
        var clientes = (await Usar<PersonaService, ServiceResult<ClientesOperativosViewModel>>(app, s => s.ObtenerClientesOperativosAsync(adminId, marca), adminId)).Data!;
        Check(clientes.Clientes.Count == 1 && clientes.Pagina!.Total == 1, "[listados] cliente por apellido");

        var pdf = await Usar<ComprobantesService, ServiceResult<ArchivoPdf>>(app, s => s.FacturaAsync(recorrido.FacturaId, adminId, false), adminId);
        Check(pdf.Exitoso && pdf.Data!.Contenido.Length > 1000, "[pdf] factura generada");
        var ajena = await Usar<ComprobantesService, ServiceResult<ArchivoPdf>>(app, s => s.FacturaAsync(recorrido.FacturaId + 100_000, adminId, true), adminId);
        Check(!ajena.Exitoso, "[pdf] una factura que no se puede consultar tampoco se descarga");
        var envio = await Usar<ComprobantesService, ServiceResult>(app, s => s.EnviarFacturaAsync(recorrido.FacturaId, adminId), adminId);
        Check(envio.Exitoso && correo.Adjuntos.Contains($"factura-orden-{recorrido.OrdenId}.pdf"), $"[pdf] factura enviada con el adjunto: {envio.Mensaje}");
        var presupuesto = await Usar<ComprobantesService, ServiceResult>(app, s => s.EnviarPresupuestoAsync(recorrido.OrdenId, adminId), adminId);
        Check(presupuesto.Exitoso, $"[pdf] presupuesto enviado: {presupuesto.Mensaje}");
    }

    private async Task RecordatoriosAsync(WebApplication app, DbContextOptions<MecaniCarContext> opciones, int clienteId)
    {
        async Task<int> Avisos()
        {
            await using var db = new MecaniCarContext(opciones);
            return await db.RecordatoriosCliente.CountAsync(r => r.Tipo == TipoRecordatorio.VolverAlTaller && r.RecursoId == clienteId);
        }
        async Task Revisar(DateTime cuando) => await Usar<RecordatoriosService, bool>(app, async s => { await s.EnviarPendientesAsync(cuando); return true; });

        var base10 = DateTime.Today.AddHours(10);
        await Revisar(base10.AddMonths(5));
        Check(await Avisos() == 0, "[recordatorio] antes de los seis meses no se avisa");
        await Revisar(base10.AddMonths(7));
        await Revisar(base10.AddMonths(7).AddDays(3));
        Check(await Avisos() == 1, "[recordatorio] a los seis meses sale un solo aviso aunque se revise de nuevo");
        await Revisar(base10.AddMonths(13));
        Check(await Avisos() == 2, "[recordatorio] a los doce meses, el segundo");
        await using var final = new MecaniCarContext(opciones);
        Check(await final.Notificaciones.CountAsync(n => n.PersonaId == clienteId && n.TipoRecurso == TipoRecursoNotificacion.NuevoTurno) == 2, "[recordatorio] y quedan en el portal");
    }

    // =====================================================================
    // RECHAZOS: las validaciones nuevas, contra la base real
    // =====================================================================

    private async Task RechazosAsync(WebApplication app, DbContextOptions<MecaniCarContext> opciones, string marca,
        int adminId, int mecanicoId, int clienteId, int clienteUsuarioId)
    {
        output.WriteLine("--- rechazos ---");
        var (ordenId, _) = await AbrirOrdenAsync(app, opciones, marca, adminId, mecanicoId, clienteId, "REC");
        var total = await PresupuestarYAprobarAsync(app, opciones, ordenId, adminId, clienteUsuarioId);
        Check((await Usar<OrdenTrabajoService, ServiceResult>(app, s => s.IniciarReparacionAsync(ordenId, adminId), adminId)).Exitoso,
            "[rechazos] reparacion iniciada");
        Check((await Usar<OrdenTrabajoService, ServiceResult>(app, s => s.FinalizarAsync(ordenId, adminId, 1), adminId)).Exitoso,
            "[rechazos] orden finalizada");

        async Task NoEmite(TipoDescuento tipo, decimal valor, string porque)
        {
            var r = await Usar<FacturaService, ServiceResult<Factura>>(app, s => s.EmitirAsync(ordenId, adminId, tipo, valor), adminId);
            Check(!r.Exitoso, $"[rechazos] {porque}: {r.Mensaje}");
            await using var db = new MecaniCarContext(opciones);
            Check(!await db.Facturas.AnyAsync(f => f.OrdenTrabajoId == ordenId), "          y no quedo ninguna factura emitida");
        }

        await NoEmite(TipoDescuento.Porcentual, 100.01m, "un descuento del 100,01 % no se emite");
        await NoEmite(TipoDescuento.Porcentual, 33.333m, "un porcentaje con tres decimales no se emite (la columna guarda dos)");
        await NoEmite(TipoDescuento.Fijo, 10.555m, "un descuento fijo con tres decimales no se emite");
        await NoEmite(TipoDescuento.Fijo, total + 1m, "un descuento fijo mayor al subtotal no se emite recortado");
        await NoEmite((TipoDescuento)7, 10m, "un tipo de descuento fuera del enum da mensaje, no excepcion");
        await NoEmite(TipoDescuento.Fijo, 1e17m, "un descuento que no entra en decimal(18,2) da mensaje, no desborde de SQL");

        var emitida = await Usar<FacturaService, ServiceResult<Factura>>(app,
            s => s.EmitirAsync(ordenId, adminId, TipoDescuento.Fijo, 500m), adminId);
        Check(emitida.Exitoso, $"[rechazos] con un descuento fijo valido si se emite: {emitida.Mensaje}");
        var facturaId = emitida.Data!.Id;
        var saldo = emitida.Data.Total;

        // La garantia pide entrega efectiva, y la entrega pide la factura pagada: por eso
        // una factura con saldo no llega siquiera a la condicion de cobro. Lo que se
        // comprueba aca es el freno que SI se alcanza; la condicion de cobro en si la
        // ejercita Garantia_NoDependeDelImporteSinoDeQueNoQuedeSaldo.
        var garantiaSinEntregar = await Usar<GarantiaService, ServiceResult<CrearGarantiaViewModel>>(app,
            s => s.ObtenerParaCrearAsync(ordenId, adminId), adminId);
        Check(!garantiaSinEntregar.Exitoso, $"[rechazos] sin entregar el vehiculo no hay garantia: {garantiaSinEntregar.Mensaje}");

        var pagoImpreciso = await Usar<FacturaService, ServiceResult<Factura>>(app,
            s => s.RegistrarPagoAsync(facturaId, saldo, MetodoPago.Efectivo, adminId, saldo, saldo + 0.001m), adminId);
        Check(!pagoImpreciso.Exitoso, $"[rechazos] un \"paga con\" de tres decimales no se registra: {pagoImpreciso.Mensaje}");

        var pagoDesbordado = await Usar<FacturaService, ServiceResult<Factura>>(app,
            s => s.RegistrarPagoAsync(facturaId, saldo, MetodoPago.Efectivo, adminId, saldo, 1e17m), adminId);
        Check(!pagoDesbordado.Exitoso, $"[rechazos] un \"paga con\" fuera de la columna tampoco: {pagoDesbordado.Mensaje}");

        await using (var db = new MecaniCarContext(opciones))
            Check(!await db.Pagos.AnyAsync(p => p.FacturaId == facturaId), "          y la factura sigue sin pagos");

        var parcial = await Usar<FacturaService, ServiceResult<Factura>>(app,
            s => s.RegistrarPagoAsync(facturaId, 100m, MetodoPago.Transferencia, adminId, saldo, 0m), adminId);
        Check(parcial.Exitoso, $"[rechazos] un pago parcial por transferencia si entra: {parcial.Mensaje}");
        var garantiaParcial = await Usar<GarantiaService, ServiceResult<CrearGarantiaViewModel>>(app,
            s => s.ObtenerParaCrearAsync(ordenId, adminId), adminId);
        Check(!garantiaParcial.Exitoso, $"[rechazos] con un pago parcial tampoco: {garantiaParcial.Mensaje}");

        var entregaConSaldo = await Usar<OrdenTrabajoService, ServiceResult>(app, s => s.EntregarAsync(ordenId, adminId), adminId);
        Check(!entregaConSaldo.Exitoso, $"[rechazos] y el vehiculo no se entrega con saldo pendiente: {entregaConSaldo.Mensaje}");
    }

    // =====================================================================
    // LIMPIEZA
    // =====================================================================

    private async Task LimpiarAsync(DbContextOptions<MecaniCarContext> opciones, string marca)
    {
        // Acotada a las personas de esta corrida y a sus ids relacionados. EF mantiene
        // DVH/DVV: nada de ExecuteDelete ni de recalcular hashes a mano.
        await using var db = new MecaniCarContext(opciones);
        var personas = await db.Personas.Where(p => p.Apellido == marca).Select(p => p.Id).ToListAsync();
        if (personas.Count == 0) return;
        var usuarios = await db.Usuarios.Where(u => personas.Contains(u.PersonaId)).Select(u => u.Id).ToListAsync();
        var vehiculos = await db.DominiosVehiculares.Where(d => personas.Contains(d.PersonaId)).Select(d => d.VehiculoId).Distinct().ToListAsync();
        var turnos = await db.Turnos.Where(t => personas.Contains(t.ClienteId)).Select(t => t.Id).ToListAsync();
        var ordenes = await db.OrdenesTrabajo.Where(o => turnos.Contains(o.IngresoVehiculo.TurnoId))
            .Select(o => o.Id).ToListAsync();
        var facturas = await db.Facturas.IgnoreQueryFilters().Where(f => ordenes.Contains(f.OrdenTrabajoId)).Select(f => f.Id).ToListAsync();
        var presupuestos = await db.Presupuestos.Where(p => ordenes.Contains(p.OrdenTrabajoId)).Select(p => p.Id).ToListAsync();
        var versiones = await db.PresupuestoVersiones.Where(v => presupuestos.Contains(v.PresupuestoId)).Select(v => v.Id).ToListAsync();
        var garantias = await db.Garantias.Where(g => ordenes.Contains(g.OrdenTrabajoId)).Select(g => g.Id).ToListAsync();
        var ingresos = await db.IngresosVehiculo.Where(i => turnos.Contains(i.TurnoId)).Select(i => i.Id).ToListAsync();
        var diagnosticos = await db.Diagnosticos.Where(d => ordenes.Contains(d.OrdenTrabajoId)).Select(d => d.Id).ToListAsync();

        async Task Borrar<T>(IQueryable<T> consulta) where T : class
        {
            var filas = await consulta.ToListAsync();
            if (filas.Count == 0) return;
            db.Set<T>().RemoveRange(filas);
            await db.SaveChangesAsync();
        }

        foreach (var ingreso in await db.IngresosVehiculo.Where(i => ingresos.Contains(i.Id) && i.GarantiaAplicadaId != null).ToListAsync())
            ingreso.GarantiaAplicadaId = null;
        await db.SaveChangesAsync();
        await Borrar(db.AnulacionesCobro.IgnoreQueryFilters().Where(a => facturas.Contains(a.FacturaId)));
        await Borrar(db.RecordatoriosCliente.Where(r => r.Tipo == TipoRecordatorio.VolverAlTaller && personas.Contains(r.RecursoId)));
        await Borrar(db.GarantiaItems.Where(i => garantias.Contains(i.GarantiaId)));
        await Borrar(db.Garantias.Where(g => garantias.Contains(g.Id)));
        await Borrar(db.Pagos.Where(p => facturas.Contains(p.FacturaId)));
        await Borrar(db.FacturaItems.Where(i => facturas.Contains(i.FacturaId)));
        await Borrar(db.Facturas.IgnoreQueryFilters().Where(f => facturas.Contains(f.Id)));
        await Borrar(db.PresupuestoVersionEvidencias.Where(e => versiones.Contains(e.PresupuestoVersionId)));
        await Borrar(db.PresupuestoVersionItems.Where(i => versiones.Contains(i.PresupuestoVersionId)));
        await Borrar(db.PresupuestoVersiones.Where(v => versiones.Contains(v.Id)));
        await Borrar(db.PresupuestoItems.Where(i => presupuestos.Contains(i.PresupuestoId)));
        await Borrar(db.PresupuestoHistoriales.Where(h => presupuestos.Contains(h.PresupuestoId)));
        await Borrar(db.Presupuestos.Where(p => presupuestos.Contains(p.Id)));
        await Borrar(db.DiagnosticoHistorialEvidencias.Where(e => db.DiagnosticoHistoriales
            .Where(h => diagnosticos.Contains(h.DiagnosticoId)).Select(h => h.Id).Contains(e.DiagnosticoHistorialId)));
        await Borrar(db.DiagnosticoHistoriales.Where(h => diagnosticos.Contains(h.DiagnosticoId)));
        await Borrar(db.Diagnosticos.Where(d => diagnosticos.Contains(d.Id)));
        await Borrar(db.Calificaciones.Where(c => ordenes.Contains(c.OrdenTrabajoId)));
        await Borrar(db.OrdenTrabajoEstados.Where(e => ordenes.Contains(e.OrdenTrabajoId)));
        await Borrar(db.OrdenesTrabajo.Where(o => ordenes.Contains(o.Id)));
        await Borrar(db.IngresosVehiculo.Where(i => ingresos.Contains(i.Id)));
        await Borrar(db.TurnoEstados.Where(e => turnos.Contains(e.TurnoId)));
        await Borrar(db.Turnos.Where(t => turnos.Contains(t.Id)));
        await Borrar(db.DominiosVehiculares.Where(d => vehiculos.Contains(d.VehiculoId)));
        await Borrar(db.Vehiculos.Where(v => vehiculos.Contains(v.Id)));
        await Borrar(db.Notificaciones.Where(n => personas.Contains(n.PersonaId)));
        await Borrar(db.Auditorias.Where(a => (a.UsuarioId != null && usuarios.Contains(a.UsuarioId.Value)) ||
            (a.Entidad == "Persona" && a.EntidadId != null && personas.Contains(a.EntidadId.Value)) ||
            (a.Entidad == "Usuario" && a.EntidadId != null && usuarios.Contains(a.EntidadId.Value)) ||
            (a.Entidad == "OrdenTrabajo" && a.EntidadId != null && ordenes.Contains(a.EntidadId.Value)) ||
            (a.Entidad == "Factura" && a.EntidadId != null && facturas.Contains(a.EntidadId.Value)) ||
            (a.Entidad == "Garantia" && a.EntidadId != null && garantias.Contains(a.EntidadId.Value)) ||
            (a.Entidad == "Vehiculo" && a.EntidadId != null && vehiculos.Contains(a.EntidadId.Value)) ||
            (a.Entidad == "Turno" && a.EntidadId != null && turnos.Contains(a.EntidadId.Value))));
        await Borrar(db.InvitacionesCliente.Where(i => personas.Contains(i.PersonaId)));
        await Borrar(db.EnlacesPasswordCliente.Where(e => usuarios.Contains(e.UsuarioId)));
        await Borrar(db.PersonaRoles.Where(r => personas.Contains(r.PersonaId)));
        await Borrar(db.CierresCaja.Where(c => usuarios.Contains(c.UsuarioId)));
        await Borrar(db.Usuarios.Where(u => usuarios.Contains(u.Id)));
        await Borrar(db.Personas.Where(p => personas.Contains(p.Id)));

        Check(!await db.Personas.AnyAsync(p => p.Apellido == marca), "los datos de prueba se borraron por EF");
    }

    // =====================================================================
    // INFRAESTRUCTURA
    // =====================================================================

    private static async Task<T> Usar<S, T>(WebApplication app, Func<S, Task<T>> accion, int actor = 0) where S : notnull
    {
        using var scope = app.Services.CreateScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext
        {
            User = actor == 0 ? new() : new(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, actor.ToString(CultureInfo.InvariantCulture)) }, "circuito"))
        };
        try { return await accion(scope.ServiceProvider.GetRequiredService<S>()); }
        finally { accessor.HttpContext = null; }
    }

    private void Check(bool condicion, string paso)
    {
        _pasos.Add((condicion ? "ok   " : "FALLA") + " " + paso);
        if (!condicion)
        {
            foreach (var registrado in _pasos) output.WriteLine(registrado);
            Assert.Fail(paso);
        }
    }

    private static string Moneda(decimal valor) => valor.ToString("N2", CultureInfo.InvariantCulture);

    // Numerico, estable dentro de la corrida y propio de ella: la marca ya es unica.
    private static string Dni(string marca, int n) =>
        "9" + ((uint)marca.GetHashCode()).ToString(CultureInfo.InvariantCulture).PadLeft(10, '0')[..9] + n;

    private static string RaizDelRepositorio()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MecaniCar360.csproj")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    // El token de activacion nunca sale por SMTP: se captura en memoria, como ya hace
    // OnboardingSqlIntegrationTests.
    private sealed class CorreoCapturado(IConfiguration config) : EmailService(config)
    {
        public System.Collections.Concurrent.ConcurrentDictionary<string, string> Tokens { get; } = new(StringComparer.OrdinalIgnoreCase);
        public System.Collections.Concurrent.ConcurrentBag<string> Adjuntos { get; } = new();
        protected override Task EnviarMensajeAsync(SmtpClient smtp, MailMessage mail)
        {
            foreach (var adjunto in mail.Attachments) Adjuntos.Add(adjunto.Name!);
            var token = Regex.Match(mail.Body, "Index#([^\"]+)");
            if (token.Success) Tokens[mail.To.Single().Address] = System.Net.WebUtility.HtmlDecode(token.Groups[1].Value);
            return Task.CompletedTask;
        }
    }
}
