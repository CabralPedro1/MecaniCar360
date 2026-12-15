using System.Security.Cryptography;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using Microsoft.EntityFrameworkCore;
using MecaniCar360.Services;
using Xunit;

namespace MecaniCar360.Concurrency;

// Ampliaciones de presupuesto, cierre sin reparación / cancelación, stock, facturación, pagos y entrega.
// Sólo contra una base descartable preparada (ver AutorregistroSqlEnvironment); verifican DVH/DVV y claves foráneas al final.
public sealed class CierreOrdenSqlTests
{
    private sealed class Escena
    {
        public string Label = "TEST_CIERRE_" + Guid.NewGuid().ToString("N");
        public int Admin, Caja, Mecanico, ClienteUsuario, ClientePersona, Orden, Consumible, Recuperable;
    }

    private static async Task<Escena> CrearAsync(AutorregistroSqlEnvironment env, EstadoOrden estado)
    {
        var f = new Escena();
        await using var s = await env.OpenAsync();
        var db = s.Db;
        var roles = await db.Roles.ToDictionaryAsync(r => r.Nombre);
        async Task<Usuario> Usuario(string rol, int n)
        {
            var email = f.Label + n + "@example.invalid";
            var persona = new Persona { Nombre = "Fixture", Apellido = f.Label, Dni = "9" + RandomNumberGenerator.GetInt32(10000000, 99999999),
                Telefono = "1123456789", Email = email, Activo = true };
            var usuario = new Usuario { Persona = persona, Username = "fixture" + Guid.NewGuid().ToString("N"), EmailLogin = email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Fixture!9a" + Guid.NewGuid().ToString("N")), PrimerLogin = false, Activo = true };
            persona.Roles.Add(new PersonaRol { Persona = persona, Rol = roles[rol] });
            db.Usuarios.Add(usuario);
            await db.SaveChangesAsync();
            return usuario;
        }
        f.Admin = (await Usuario("ADMIN", 0)).Id;
        f.Caja = (await Usuario("CAJA", 1)).Id;
        var mecanico = await Usuario("MECANICO", 2);
        f.Mecanico = mecanico.Id;
        var cliente = await Usuario("CLIENTE", 3);
        f.ClienteUsuario = cliente.Id; f.ClientePersona = cliente.PersonaId;
        var ahora = DateTime.UtcNow;
        db.InvitacionesCliente.Add(new InvitacionCliente { PersonaId = f.ClientePersona, EmailDestino = cliente.EmailLogin,
            TokenHash = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), FechaCreacion = ahora.AddHours(-1),
            FechaExpiracion = ahora.AddHours(47), FechaConsumida = ahora, EmitidaPorUsuarioId = f.Admin });
        var marca = new Marca { Nombre = f.Label };
        var vehiculo = new Vehiculo { Marca = marca, Modelo = new Modelo { Nombre = f.Label, Marca = marca },
            Patente = "ZZ" + RandomNumberGenerator.GetInt32(100, 1000) + (char)('A' + RandomNumberGenerator.GetInt32(26)) + (char)('A' + RandomNumberGenerator.GetInt32(26)),
            Anio = 2024, Kilometraje = 100 };
        db.DominiosVehiculares.Add(new DominioVehicular { PersonaId = f.ClientePersona, Vehiculo = vehiculo, FechaDesde = DateTime.Now.AddDays(-1) });
        await db.SaveChangesAsync();
        var slot = DateTime.Today.AddDays(30).AddHours(10);
        while (await db.Turnos.AnyAsync(t => t.FechaInicio.Date == slot.Date) || await db.CuposRecepcionFecha.AnyAsync(e => e.Fecha == slot.Date))
            slot = slot.AddDays(1);
        var turno = new Turno { ClienteId = f.ClientePersona, VehiculoId = vehiculo.Id, Tipo = TipoTurno.Diagnostico, FechaInicio = slot,
            Motivo = f.Label, Estado = EstadoTurno.Confirmado, CreadoPorUsuarioId = f.Admin };
        turno.HistorialEstados.Add(new TurnoEstadoHistorial { Estado = EstadoTurno.Confirmado, UsuarioId = f.Admin, FechaCambio = DateTime.Now, Observaciones = f.Label });
        db.Turnos.Add(turno);
        await db.SaveChangesAsync();
        await using (var recepcion = await env.OpenAsync(f.Admin))
        {
            var resultado = await recepcion.Recepcion.RegistrarIngresoYCrearOrdenAsync(new MecaniCar360.Models.ViewModels.RegistrarIngresoViewModel
            {
                TurnoId = turno.Id, VehiculoId = vehiculo.Id, Kilometraje = 100, NivelCombustible = NivelCombustible.Medio,
                EstadoExterior = EstadoExteriorRecepcion.SinDanosVisiblesDeclarados, VerificadoConCliente = true
            }, f.Admin);
            Assert.True(resultado.Exitoso, resultado.Mensaje);
            f.Orden = resultado.Data!.Id;
        }

        var proveedor = new Proveedor { Nombre = f.Label, Apellido = "Fixture", Telefono = "1123456789", Email = f.Label + "p@example.invalid", FechaCreacion = DateTime.UtcNow };
        Repuesto Pieza(string nombre, decimal precio, bool recuperable)
        {
            var r = new Repuesto { SKU = Guid.NewGuid().ToString("N")[..30], Nombre = nombre + f.Label, PrecioVenta = precio, StockActual = 10, StockMinimo = 0, Recuperable = recuperable };
            var oferta = new ProveedorRepuesto { Repuesto = r, Proveedor = proveedor, PrecioCompraActual = 5m };
            db.LotesRepuesto.Add(new LoteRepuesto { Repuesto = r, ProveedorRepuesto = oferta, CodigoLote = Guid.NewGuid().ToString("N"),
                CantidadIngresada = 10, CantidadDisponible = 10, PrecioCompra = 5m, FechaIngreso = DateTime.UtcNow.AddDays(-1) });
            return r;
        }
        var consumible = Pieza("Aceite ", 20m, false);
        var recuperable = Pieza("Pieza ", 50m, true);
        var orden = await db.OrdenesTrabajo.SingleAsync(o => o.Id == f.Orden);
        if (estado != EstadoOrden.Pendiente)
        {
            orden.MecanicoId = mecanico.PersonaId;
            orden.EstadoActual = EstadoOrden.Diagnostico;
            db.Diagnosticos.Add(new Diagnostico { OrdenTrabajoId = f.Orden, DescripcionActual = f.Label, FechaUltimaModificacion = DateTime.Now });
        }
        await db.SaveChangesAsync();
        f.Consumible = consumible.Id; f.Recuperable = recuperable.Id;
        return f;
    }

    private static async Task<int> PresupuestoAsync(AutorregistroSqlEnvironment env, Escena f, params (string Desc, int Cant, decimal Precio, int? Repuesto)[] items)
    {
        await using var a = await env.OpenAsync(f.Mecanico);
        var presupuestoId = await a.Db.Presupuestos.Where(p => p.OrdenTrabajoId == f.Orden).Select(p => (int?)p.Id).SingleOrDefaultAsync();
        if (presupuestoId == null)
        {
            Assert.True((await a.Presupuestos.CrearAsync(f.Orden, f.Mecanico)).Exitoso);
            presupuestoId = await a.Db.Presupuestos.Where(p => p.OrdenTrabajoId == f.Orden).Select(p => p.Id).SingleAsync();
        }
        foreach (var i in items)
        {
            var r = await a.Presupuestos.AgregarItemAsync(presupuestoId.Value, f.Mecanico, i.Desc, i.Cant, i.Precio, i.Repuesto);
            Assert.True(r.Exitoso, r.Mensaje);
        }
        return presupuestoId.Value;
    }

    private static async Task<int> EnviarAsync(AutorregistroSqlEnvironment env, Escena f, int presupuestoId)
    {
        await using var a = await env.OpenAsync(f.Mecanico);
        var r = await a.Presupuestos.EnviarAprobacionAsync(presupuestoId, f.Mecanico);
        Assert.True(r.Exitoso, r.Mensaje);
        return await a.Db.PresupuestoVersiones.Where(v => v.PresupuestoId == presupuestoId).OrderByDescending(v => v.NumeroVersion).Select(v => v.Id).FirstAsync();
    }

    private static async Task DecidirAsync(AutorregistroSqlEnvironment env, Escena f, int versionId, bool aprobar)
    {
        await using var a = await env.OpenAsync(f.ClienteUsuario);
        var r = aprobar ? await a.Presupuestos.AprobarAsync(versionId, f.ClienteUsuario) : await a.Presupuestos.RechazarAsync(versionId, f.ClienteUsuario, "No se autoriza");
        Assert.True(r.Exitoso, r.Mensaje);
    }

    private static async Task<int> PresupuestoCompletoAprobadoAsync(AutorregistroSqlEnvironment env, Escena f)
    {
        var p = await PresupuestoAsync(env, f, ("Mano de obra", 2, 250m, null), ("Aceite", 2, 20m, f.Consumible), ("Pieza", 1, 50m, f.Recuperable));
        await DecidirAsync(env, f, await EnviarAsync(env, f, p), true);
        return p;
    }

    private static async Task<EstadoOrden> EstadoAsync(AutorregistroSqlEnvironment env, int orden)
    {
        await using var r = await env.OpenAsync();
        return await r.Db.OrdenesTrabajo.Where(o => o.Id == orden).Select(o => o.EstadoActual).SingleAsync();
    }

    private static async Task<int> StockAsync(AutorregistroSqlEnvironment env, int repuesto)
    {
        await using var r = await env.OpenAsync();
        var stock = await r.Db.Repuestos.Where(x => x.Id == repuesto).Select(x => x.StockActual).SingleAsync();
        Assert.Equal(stock, await r.Db.LotesRepuesto.Where(l => l.RepuestoId == repuesto).SumAsync(l => l.CantidadDisponible));
        return stock;
    }

    private static async Task<Factura> FacturarAsync(AutorregistroSqlEnvironment env, Escena f, int usuario)
    {
        await using var a = await env.OpenAsync(usuario);
        var r = await a.Facturas.EmitirAsync(f.Orden, usuario);
        Assert.True(r.Exitoso, r.Mensaje);
        Assert.False((await a.Facturas.EmitirAsync(f.Orden, usuario)).Exitoso);   // sin facturación duplicada
        return await a.Db.Facturas.Include(x => x.Items).SingleAsync(x => x.OrdenTrabajoId == f.Orden);
    }

    // Pagos parciales, rechazo del sobrepago y entrega (el vehículo sale sólo con la factura saldada).
    private static async Task PagarYEntregarAsync(AutorregistroSqlEnvironment env, Escena f, Factura factura)
    {
        await using var a = await env.OpenAsync(f.Caja);
        if (factura.Total > 0)
        {
            Assert.False((await a.Ordenes.EntregarAsync(f.Orden, f.Caja)).Exitoso);          // factura sin pagar
            var parcial = Math.Min(10m, factura.Total);
            var p1 = await a.Facturas.RegistrarPagoAsync(factura.Id, parcial, MetodoPago.Efectivo, f.Caja, factura.Total);
            Assert.True(p1.Exitoso, p1.Mensaje);
            if (factura.Total > parcial)
            {
                Assert.False((await a.Facturas.RegistrarPagoAsync(factura.Id, factura.Total, MetodoPago.Efectivo, f.Caja, factura.Total - parcial)).Exitoso); // sobrepago
                Assert.False((await a.Ordenes.EntregarAsync(f.Orden, f.Caja)).Exitoso);      // saldo pendiente
                var p2 = await a.Facturas.RegistrarPagoAsync(factura.Id, factura.Total - parcial, MetodoPago.Efectivo, f.Caja, factura.Total - parcial);
                Assert.True(p2.Exitoso, p2.Mensaje);
            }
        }
        var entrega = await a.Ordenes.EntregarAsync(f.Orden, f.Caja);
        Assert.True(entrega.Exitoso, entrega.Mensaje);
        Assert.Equal(EstadoOrden.Entregado, await a.Db.OrdenesTrabajo.Where(o => o.Id == f.Orden).Select(o => o.EstadoActual).SingleAsync());
    }

    // Orden en Diagnóstico con costo 100 y material entregado durante el diagnóstico; presupuesto inicial rechazado.
    private static async Task<Escena> OrdenRechazadaAsync(AutorregistroSqlEnvironment env, int consumibles, int recuperables)
    {
        var f = await CrearAsync(env, EstadoOrden.Diagnostico);
        await using (var a = await env.OpenAsync(f.Mecanico))
            Assert.True((await a.Ordenes.ActualizarCostoDiagnosticoAsync(f.Orden, 100m, f.Mecanico)).Exitoso);
        await using (var a = await env.OpenAsync(f.Admin))
        {
            if (consumibles > 0) Assert.True((await a.Stock.RegistrarSalidaAsync(f.Consumible, consumibles, f.Admin, "diagnóstico", f.Orden, Guid.NewGuid())).Exitoso);
            if (recuperables > 0) Assert.True((await a.Stock.RegistrarSalidaAsync(f.Recuperable, recuperables, f.Admin, "diagnóstico", f.Orden, Guid.NewGuid())).Exitoso);
        }
        var p = await PresupuestoAsync(env, f, ("Mano de obra", 2, 250m, null), ("Aceite", 2, 20m, f.Consumible));
        await DecidirAsync(env, f, await EnviarAsync(env, f, p), false);
        Assert.Equal(EstadoOrden.Rechazado, await EstadoAsync(env, f.Orden));
        return f;
    }

    private static CerrarOrdenRequest CierreRechazada(Escena f, params (int Repuesto, int Cantidad)[] utilizado)
    {
        var r = new CerrarOrdenRequest { OrdenTrabajoId = f.Orden, Motivo = MotivoCierreOrden.DesistimientoCliente, Detalle = "Presupuesto rechazado por el cliente" };
        foreach (var (repuesto, cantidad) in utilizado) r.Utilizadas[repuesto] = cantidad;
        return r;
    }

    [AutorregistroSqlTheory, Trait("Category", "CierreOrdenSql")]
    [InlineData(0)]
    public async Task RechazoInicial_ExigeCierreAdministrativo_ConDeclaracionDeMateriales_YFacturaSoloLoVerificado(int _)
    {
        var env = new AutorregistroSqlEnvironment();
        try
        {
            // A) Sin materiales: no se factura sin cierre; el cierre sólo cobra el diagnóstico.
            var a1 = await OrdenRechazadaAsync(env, 0, 0);
            await using (var c = await env.OpenAsync(a1.Caja)) Assert.False((await c.Facturas.EmitirAsync(a1.Orden, a1.Caja)).Exitoso);
            await using (var c = await env.OpenAsync(a1.Caja)) Assert.True((await c.Cierres.CerrarCompletoAsync(CierreRechazada(a1), a1.Caja)).Exitoso);
            Assert.Equal(EstadoOrden.Finalizado, await EstadoAsync(env, a1.Orden));
            var fa = await FacturarAsync(env, a1, a1.Caja);
            Assert.Equal(100m, fa.Total);
            await PagarYEntregarAsync(env, a1, fa);

            // B) Consumibles del diagnóstico (egresos manuales): están comprendidos en la tarifa del diagnóstico. No integran el
            //    material de reparación, no se facturan por separado y no se reintegran; el stock refleja el consumo físico.
            var b = await OrdenRechazadaAsync(env, 2, 1);
            Assert.Equal(8, await StockAsync(env, b.Consumible)); Assert.Equal(9, await StockAsync(env, b.Recuperable));
            await using (var c = await env.OpenAsync(b.Caja)) Assert.False((await c.Facturas.EmitirAsync(b.Orden, b.Caja)).Exitoso);   // sin cierre no se factura
            await using (var c = await env.OpenAsync(b.ClienteUsuario)) Assert.False((await c.Cierres.CerrarCompletoAsync(CierreRechazada(b), b.ClienteUsuario)).Exitoso);
            await using (var c = await env.OpenAsync(b.Mecanico)) Assert.False((await c.Cierres.CerrarCompletoAsync(CierreRechazada(b), b.Mecanico)).Exitoso);
            await using (var c = await env.OpenAsync(b.Caja))
            {
                var formulario = await c.Cierres.ObtenerFormularioAsync(b.Orden, b.Caja);
                Assert.True(formulario.Exitoso);
                Assert.Empty(formulario.Data!.Materiales);                                                                      // no hay material de reparación autorizado
                Assert.False((await c.Cierres.CerrarCompletoAsync(CierreRechazada(b, (b.Consumible, 1)), b.Caja)).Exitoso);    // no puede declararse como utilizado material no autorizado
                Assert.True((await c.Cierres.CerrarCompletoAsync(CierreRechazada(b), b.Caja)).Exitoso);
                Assert.False((await c.Cierres.CerrarCompletoAsync(CierreRechazada(b), b.Caja)).Exitoso);                       // un solo cierre
            }
            Assert.Equal(8, await StockAsync(env, b.Consumible)); Assert.Equal(9, await StockAsync(env, b.Recuperable));       // sin reintegros: consumo físico intacto
            await using (var r = await env.OpenAsync())
            {
                var cierre = await r.Db.CierresOrden.Include(x => x.Materiales).SingleAsync(x => x.OrdenTrabajoId == b.Orden);
                Assert.Equal((EstadoOrden.Rechazado, EstadoOrden.Finalizado, ResultadoCierreOrden.PresupuestoInicialRechazado), (cierre.EstadoAnterior, cierre.EstadoResultante, cierre.Resultado));
                Assert.Empty(cierre.Materiales);
                Assert.Equal(0, await r.Db.MovimientosStock.CountAsync(m => m.OrdenTrabajoId == b.Orden && m.Tipo == TipoMovimientoStock.ReintegroOrdenTrabajo));
                Assert.Equal(2, await r.Db.MovimientosStock.CountAsync(m => m.OrdenTrabajoId == b.Orden && m.Tipo == TipoMovimientoStock.EgresoOrdenTrabajo));   // egresos originales intactos
                Assert.Null((await r.Db.OrdenesTrabajo.SingleAsync(o => o.Id == b.Orden)).FechaFin);
            }
            var fb = await FacturarAsync(env, b, b.Caja);
            Assert.Equal(100m, fb.Total);   // sólo el diagnóstico: sus consumibles no se facturan aparte
            Assert.Single(fb.Items);
            await PagarYEntregarAsync(env, b, fb);

            // C) ADMIN cierra la misma situación: mismo resultado; la propiedad Recuperable no altera la facturación ni el stock.
            var c3 = await OrdenRechazadaAsync(env, 2, 1);
            await using (var c = await env.OpenAsync(c3.Admin)) Assert.True((await c.Cierres.CerrarCompletoAsync(CierreRechazada(c3), c3.Admin)).Exitoso);
            Assert.Equal((8, 9), (await StockAsync(env, c3.Consumible), await StockAsync(env, c3.Recuperable)));
            var fc = await FacturarAsync(env, c3, c3.Caja);
            Assert.Equal(100m, fc.Total);
            await PagarYEntregarAsync(env, c3, fc);

            // D) El texto reservado a las aprobaciones no puede usarse en una salida manual.
            await using (var c = await env.OpenAsync(c3.Admin))
                Assert.False((await c.Stock.RegistrarSalidaAsync(c3.Consumible, 1, c3.Admin, "Aprobación de versión #1 falsa", c3.Orden, Guid.NewGuid())).Exitoso);
        }
        finally { await env.VerifyAsync(); }
    }

    [AutorregistroSqlTheory, Trait("Category", "CierreOrdenSql")]
    [InlineData(0)]
    public async Task EnReparacion_SoloAmpliaciones_NoSeQuitanNiReducenConceptosAutorizados_YElRechazoConservaElAlcance(int _)
    {
        var env = new AutorregistroSqlEnvironment();
        try
        {
            var f = await CrearAsync(env, EstadoOrden.Diagnostico);
            var p = await PresupuestoAsync(env, f, ("Mano de obra", 2, 250m, null), ("Aceite", 2, 20m, f.Consumible));
            // Antes de iniciar: se puede quitar/reducir mediante una nueva versión aprobada por el cliente.
            await DecidirAsync(env, f, await EnviarAsync(env, f, p), true);
            await using (var a = await env.OpenAsync(f.Mecanico))
                Assert.True((await a.Presupuestos.AgregarItemAsync(p, f.Mecanico, "Extra previo", 1, 30m)).Exitoso);
            await DecidirAsync(env, f, await EnviarAsync(env, f, p), true);
            await using (var a = await env.OpenAsync(f.Mecanico))
            {
                var extra = await a.Db.PresupuestoItems.Where(i => i.PresupuestoId == p && i.Descripcion == "Extra previo").Select(i => i.Id).SingleAsync();
                Assert.True((await a.Presupuestos.EliminarItemAsync(p, extra, f.Mecanico)).Exitoso);
            }
            await DecidirAsync(env, f, await EnviarAsync(env, f, p), true);   // Aprobado: la reducción es válida
            await using (var a = await env.OpenAsync(f.Mecanico))
                Assert.True((await a.Ordenes.IniciarReparacionAsync(f.Orden, f.Mecanico)).Exitoso);

            // Iniciada la reparación: no se envía una versión que quite un trabajo, un material o reduzca cantidades.
            int trabajo, material;
            await using (var r = await env.OpenAsync())
            {
                trabajo = await r.Db.PresupuestoItems.Where(i => i.PresupuestoId == p && i.Descripcion == "Mano de obra").Select(i => i.Id).SingleAsync();
                material = await r.Db.PresupuestoItems.Where(i => i.PresupuestoId == p && i.RepuestoId == f.Consumible).Select(i => i.Id).SingleAsync();
            }
            await using (var a = await env.OpenAsync(f.Mecanico))
            {
                Assert.True((await a.Presupuestos.EliminarItemAsync(p, trabajo, f.Mecanico)).Exitoso);
                Assert.False((await a.Presupuestos.EnviarAprobacionAsync(p, f.Mecanico)).Exitoso);          // quitar un trabajo autorizado
            }
            await using (var a = await env.OpenAsync(f.Mecanico))
            {
                Assert.True((await a.Presupuestos.AgregarItemAsync(p, f.Mecanico, "Mano de obra", 2, 250m)).Exitoso);   // repuesto el trabajo...
                Assert.True((await a.Presupuestos.EliminarItemAsync(p, material, f.Mecanico)).Exitoso);
                Assert.False((await a.Presupuestos.EnviarAprobacionAsync(p, f.Mecanico)).Exitoso);          // ...pero se quitó el material
            }
            Assert.Equal(EstadoOrden.EnReparacion, await EstadoAsync(env, f.Orden));
            await using (var r = await env.OpenAsync())
                Assert.Equal(3, await r.Db.PresupuestoVersiones.CountAsync(v => v.PresupuestoId == p));       // nada se envió

            // Ampliación válida: se agrega y se amplía; el rechazo conserva lo aprobado.
            await using (var a = await env.OpenAsync(f.Mecanico))
            {
                Assert.True((await a.Presupuestos.AgregarItemAsync(p, f.Mecanico, "Aceite", 2, 20m, f.Consumible)).Exitoso);
                Assert.True((await a.Presupuestos.AgregarItemAsync(p, f.Mecanico, "Trabajo adicional", 1, 80m)).Exitoso);
            }
            await DecidirAsync(env, f, await EnviarAsync(env, f, p), false);
            await using (var r = await env.OpenAsync())
            {
                var vigente = await r.Db.PresupuestoVersiones.Include(v => v.Items).Where(v => v.PresupuestoId == p && v.Decision == EstadoPresupuestoVersion.Aprobado).OrderByDescending(v => v.NumeroVersion).FirstAsync();
                Assert.Equal(2, vigente.Items.Count);   // trabajo + material aprobados, sin lo rechazado
                var borrador = await r.Db.PresupuestoItems.Where(i => i.PresupuestoId == p).CountAsync();
                Assert.Equal(2, borrador);              // borrador restaurado al alcance aprobado
            }
            Assert.Equal(EstadoOrden.EnReparacion, await EstadoAsync(env, f.Orden));
            await using (var a = await env.OpenAsync(f.Mecanico))
            {
                Assert.True((await a.Presupuestos.AgregarItemAsync(p, f.Mecanico, "Trabajo adicional", 1, 80m)).Exitoso);
                Assert.True((await a.Presupuestos.AgregarItemAsync(p, f.Mecanico, "Aceite", 1, 20m, f.Consumible)).Exitoso);
            }
            await DecidirAsync(env, f, await EnviarAsync(env, f, p), true);
            Assert.Equal(7, await StockAsync(env, f.Consumible));   // 10 - 2 - 1 adicional
            Assert.Equal(EstadoOrden.EnReparacion, await EstadoAsync(env, f.Orden));
        }
        finally { await env.VerifyAsync(); }
    }

    [AutorregistroSqlTheory, Trait("Category", "CierreOrdenSql")]
    [InlineData(0)]
    public async Task Ampliaciones_ConservanLaUltimaVersionAprobada_SinDuplicarStock_YFacturanElAlcanceVigente(int _)
    {
        var env = new AutorregistroSqlEnvironment();
        try
        {
            var f = await CrearAsync(env, EstadoOrden.Diagnostico);
            await using (var a = await env.OpenAsync(f.Mecanico))
                Assert.True((await a.Ordenes.ActualizarCostoDiagnosticoAsync(f.Orden, 100m, f.Mecanico)).Exitoso);
            var p = await PresupuestoAsync(env, f, ("Mano de obra", 2, 250m, null), ("Aceite", 2, 20m, f.Consumible));
            var v1 = await EnviarAsync(env, f, p);
            Assert.Equal(EstadoOrden.EsperandoAprobacion, await EstadoAsync(env, f.Orden));
            await DecidirAsync(env, f, v1, true);
            Assert.Equal(8, await StockAsync(env, f.Consumible));
            await using (var a = await env.OpenAsync(f.Mecanico))
                Assert.True((await a.Ordenes.IniciarReparacionAsync(f.Orden, f.Mecanico)).Exitoso);

            // Ampliación pendiente: la orden sigue en reparación, v1 sigue vigente, no se consume nada más.
            await using (var a = await env.OpenAsync(f.Mecanico))
                Assert.True((await a.Presupuestos.AgregarItemAsync(p, f.Mecanico, "Aceite adicional", 1, 20m, f.Consumible)).Exitoso);
            var v2 = await EnviarAsync(env, f, p);
            Assert.Equal(EstadoOrden.EnReparacion, await EstadoAsync(env, f.Orden));
            Assert.Equal(8, await StockAsync(env, f.Consumible));
            await using (var a = await env.OpenAsync(f.Mecanico))
                Assert.False((await a.Ordenes.FinalizarAsync(f.Orden, f.Mecanico, 1)).Exitoso);          // no se cierra con una ampliación sin decidir
            await using (var a = await env.OpenAsync(f.Caja))
                Assert.False((await a.Facturas.EmitirAsync(f.Orden, f.Caja)).Exitoso);                   // ni se factura

            // Rechazo de la ampliación: se conserva v1, la orden NO pasa a Rechazado y el borrador vuelve al alcance aprobado.
            await DecidirAsync(env, f, v2, false);
            await using (var r = await env.OpenAsync())
            {
                var pres = await r.Db.Presupuestos.Include(x => x.Items).SingleAsync(x => x.Id == p);
                var vs = await r.Db.PresupuestoVersiones.Where(v => v.PresupuestoId == p).OrderBy(v => v.NumeroVersion).ToListAsync();
                Assert.Equal(new[] { EstadoPresupuestoVersion.Aprobado, EstadoPresupuestoVersion.Rechazado }, vs.Select(v => v.Decision).ToArray());
                Assert.Equal(EstadoPresupuesto.Aprobado, pres.Estado);
                Assert.Equal((2, 540m), (pres.Items.Count, pres.Total));
                Assert.Equal("No se autoriza", vs[1].MotivoRechazo);
            }
            Assert.Equal(EstadoOrden.EnReparacion, await EstadoAsync(env, f.Orden));
            Assert.Equal(8, await StockAsync(env, f.Consumible));

            // Ampliación aprobada: sólo se consume la diferencia (sin duplicar lo ya descontado).
            await using (var a = await env.OpenAsync(f.Mecanico))
                Assert.True((await a.Presupuestos.AgregarItemAsync(p, f.Mecanico, "Aceite adicional", 2, 20m, f.Consumible)).Exitoso);
            await DecidirAsync(env, f, await EnviarAsync(env, f, p), true);
            Assert.Equal(6, await StockAsync(env, f.Consumible));
            Assert.Equal(EstadoOrden.EnReparacion, await EstadoAsync(env, f.Orden));

            // Reducción de alcance en una nueva versión: lo comprometido de más vuelve al inventario con trazabilidad.
            await using (var a = await env.OpenAsync(f.Mecanico))
            {
                var extra = await a.Db.PresupuestoItems.Where(i => i.PresupuestoId == p && i.Descripcion == "Aceite adicional").Select(i => i.Id).SingleAsync();
                Assert.True((await a.Presupuestos.EliminarItemAsync(p, extra, f.Mecanico)).Exitoso);
            }
            // Con la reparación en curso no se quitan ni reducen conceptos autorizados (se cancela declarando lo utilizado).
            await using (var a = await env.OpenAsync(f.Mecanico))
                Assert.False((await a.Presupuestos.EnviarAprobacionAsync(p, f.Mecanico)).Exitoso);   // no se envía una versión que reduce lo autorizado
            Assert.Equal(6, await StockAsync(env, f.Consumible));
            await using (var r = await env.OpenAsync())
            {
                var egresos = await r.Db.MovimientosStock.Where(m => m.OrdenTrabajoId == f.Orden && m.Tipo == TipoMovimientoStock.EgresoOrdenTrabajo).SumAsync(m => m.Cantidad);
                Assert.Equal(0, await r.Db.MovimientosStock.CountAsync(m => m.OrdenTrabajoId == f.Orden && m.Tipo == TipoMovimientoStock.ReintegroOrdenTrabajo));
                Assert.Equal(-4, egresos);
                Assert.Equal(3, await r.Db.PresupuestoVersiones.CountAsync(v => v.PresupuestoId == p));   // historial completo conservado
            }

            await using (var a = await env.OpenAsync(f.Mecanico))
                Assert.True((await a.Ordenes.FinalizarAsync(f.Orden, f.Mecanico, 1)).Exitoso);
            var factura = await FacturarAsync(env, f, f.Caja);
            Assert.Equal(580m, factura.Total);   // última versión aprobada (v3, con aceite adicional); nada de lo rechazado
            Assert.Equal(3, factura.Items.Count);
            await PagarYEntregarAsync(env, f, factura);
        }
        finally { await env.VerifyAsync(); }
    }

    [AutorregistroSqlTheory, Trait("Category", "CierreOrdenSql")]
    [InlineData(EstadoOrden.Pendiente)]
    [InlineData(EstadoOrden.Diagnostico)]
    [InlineData(EstadoOrden.EsperandoAprobacion)]
    [InlineData(EstadoOrden.Aprobado)]
    [InlineData(EstadoOrden.EnReparacion)]
    public async Task Cierre_DesdeCadaEstadoOperativo_PasaAFinalizadoConRegistro_FacturaLoUtilizado_Y_Entrega(EstadoOrden origen)
    {
        var env = new AutorregistroSqlEnvironment();
        try
        {
            var f = await CrearAsync(env, origen);
            var realizadas = new Dictionary<int, int?>();
            var utilizado = new Dictionary<int, int?>();
            decimal esperado = 0m;
            if (origen != EstadoOrden.Pendiente)
            {
                await using var a = await env.OpenAsync(f.Mecanico);
                Assert.True((await a.Ordenes.ActualizarCostoDiagnosticoAsync(f.Orden, 100m, f.Mecanico)).Exitoso);
                esperado = 100m;
            }
            if (origen == EstadoOrden.EsperandoAprobacion)
            {
                var p = await PresupuestoAsync(env, f, ("Mano de obra", 2, 250m, null));
                await EnviarAsync(env, f, p);
            }
            if (origen is EstadoOrden.Aprobado or EstadoOrden.EnReparacion)
            {
                await PresupuestoCompletoAprobadoAsync(env, f);
                Assert.Equal(8, await StockAsync(env, f.Consumible));
                Assert.Equal(9, await StockAsync(env, f.Recuperable));
            }
            if (origen == EstadoOrden.EnReparacion)
            {
                await using (var a = await env.OpenAsync(f.Mecanico))
                    Assert.True((await a.Ordenes.IniciarReparacionAsync(f.Orden, f.Mecanico)).Exitoso);
                await using var r = await env.OpenAsync();
                var trabajo = await r.Db.PresupuestoVersionItems.Where(i => i.PresupuestoVersion.Presupuesto.OrdenTrabajoId == f.Orden && i.RepuestoId == null).Select(i => i.Id).SingleAsync();
                realizadas[trabajo] = 1;                     // se hizo la mitad del trabajo: 1 × 250
                utilizado[f.Consumible] = 1;                 // 1 de 2 consumibles utilizado: 1 × 20
                utilizado[f.Recuperable] = 1;                // pieza recuperable que permanece instalada: se cobra 1 × 50
                esperado += 250m + 20m + 50m;
            }
            var stockConsumibleAntes = await StockAsync(env, f.Consumible);
            var stockRecuperableAntes = await StockAsync(env, f.Recuperable);

            await using (var a = await env.OpenAsync(f.Caja))
            {
                var r = await a.Cierres.CerrarCompletoAsync(new CerrarOrdenRequest { OrdenTrabajoId = f.Orden, Motivo = MotivoCierreOrden.DesistimientoCliente,
                    Detalle = "El cliente desiste", Realizadas = realizadas, Utilizadas = utilizado }, f.Caja);
                Assert.True(r.Exitoso, r.Mensaje);
                Assert.False((await a.Cierres.CerrarCompletoAsync(new CerrarOrdenRequest { OrdenTrabajoId = f.Orden, Motivo = MotivoCierreOrden.Otro, Detalle = "x" }, f.Caja)).Exitoso);   // un solo cierre
            }

            await using (var r = await env.OpenAsync())
            {
                var orden = await r.Db.OrdenesTrabajo.Include(o => o.HistorialEstados).SingleAsync(o => o.Id == f.Orden);
                Assert.Equal(EstadoOrden.Finalizado, orden.EstadoActual);
                Assert.Null(orden.FechaFin);                                       // no es una reparación finalizada
                Assert.Equal(EstadoOrden.Finalizado, orden.HistorialEstados.OrderBy(h => h.Id).Last().Estado);
                var cierre = await r.Db.CierresOrden.Include(c => c.Items).Include(c => c.Materiales).SingleAsync(c => c.OrdenTrabajoId == f.Orden);
                Assert.Equal((origen, EstadoOrden.Finalizado, f.Caja, MotivoCierreOrden.DesistimientoCliente),
                    (cierre.EstadoAnterior, cierre.EstadoResultante, cierre.UsuarioId, cierre.Motivo));
                Assert.Equal(origen == EstadoOrden.EnReparacion ? ResultadoCierreOrden.ReparacionCancelada : ResultadoCierreOrden.CerradaSinReparacion, cierre.Resultado);
                Assert.Equal("El cliente desiste", cierre.Detalle);
                Assert.True(await r.Db.Auditorias.AnyAsync(x => x.Accion == "ORDEN_CERRADA"));
                // Nada se elimina: diagnóstico, presupuesto, versiones y egresos permanecen.
                Assert.Equal(origen != EstadoOrden.Pendiente, await r.Db.Diagnosticos.AnyAsync(d => d.OrdenTrabajoId == f.Orden));
                if (origen is EstadoOrden.Aprobado or EstadoOrden.EnReparacion)
                {
                    Assert.Equal(2, await r.Db.MovimientosStock.CountAsync(m => m.OrdenTrabajoId == f.Orden && m.Tipo == TipoMovimientoStock.EgresoOrdenTrabajo));
                    Assert.Equal(2, cierre.Materiales.Count);
                }
            }

            // Stock: lo no utilizado o devuelto vuelve; lo utilizado o instalado queda consumido, sin importar su clasificación.
            if (origen == EstadoOrden.Aprobado) { Assert.Equal(10, await StockAsync(env, f.Consumible)); Assert.Equal(10, await StockAsync(env, f.Recuperable)); }
            if (origen == EstadoOrden.EnReparacion) { Assert.Equal(9, await StockAsync(env, f.Consumible)); Assert.Equal(9, await StockAsync(env, f.Recuperable)); }
            if (origen is not (EstadoOrden.Aprobado or EstadoOrden.EnReparacion)) Assert.Equal((10, 10), (stockConsumibleAntes, stockRecuperableAntes));

            // Cerrada: ya no admite trabajo técnico ni más salidas de stock.
            await using (var a = await env.OpenAsync(f.Admin))
                Assert.False((await a.Stock.RegistrarSalidaAsync(f.Consumible, 1, f.Admin, "tras cierre", f.Orden, Guid.NewGuid())).Exitoso);
            await using (var a = await env.OpenAsync(f.Mecanico))
            {
                Assert.False((await a.Ordenes.FinalizarAsync(f.Orden, f.Mecanico, 1)).Exitoso);
                Assert.False((await a.Ordenes.IniciarReparacionAsync(f.Orden, f.Mecanico)).Exitoso);
            }

            var factura = await FacturarAsync(env, f, f.Caja);
            Assert.Equal(esperado, factura.Total);
            Assert.Equal(esperado == 0m ? EstadoFactura.Pagada : EstadoFactura.Emitida, factura.Estado);
            await PagarYEntregarAsync(env, f, factura);
            await using var fin = await env.OpenAsync();
            Assert.False(await fin.Db.Garantias.AnyAsync(g => g.OrdenTrabajoId == f.Orden));   // sin garantía
        }
        finally { await env.VerifyAsync(); }
    }

    [AutorregistroSqlTheory, Trait("Category", "CierreOrdenSql")]
    [InlineData(0)]
    public async Task Cierre_SinRespuestaDelCliente_RegistraLaVersionPendienteComoRechazada_Y_NoEliminaNada(int _)
    {
        var env = new AutorregistroSqlEnvironment();
        try
        {
            var f = await CrearAsync(env, EstadoOrden.Diagnostico);
            var p = await PresupuestoAsync(env, f, ("Mano de obra", 1, 100m, null));
            var v = await EnviarAsync(env, f, p);
            await using (var a = await env.OpenAsync(f.Admin))
            {
                var r = await a.Cierres.CerrarCompletoAsync(new CerrarOrdenRequest { OrdenTrabajoId = f.Orden, Motivo = MotivoCierreOrden.SinRespuestaCliente, Detalle = "Sin respuesta tras tres intentos" }, f.Admin);
                Assert.True(r.Exitoso, r.Mensaje);
            }
            await using (var r2 = await env.OpenAsync())
            {
                var version = await r2.Db.PresupuestoVersiones.Include(x => x.Presupuesto).SingleAsync(x => x.Id == v);
                Assert.Equal((EstadoPresupuestoVersion.Rechazado, EstadoPresupuesto.Rechazado), (version.Decision, version.Presupuesto.Estado));
                Assert.Equal(1, await r2.Db.PresupuestoVersiones.CountAsync(x => x.PresupuestoId == p));
            }
            // Sin diagnóstico cobrable ni trabajos: la factura resuelve en 0 y queda saldada.
            var factura = await FacturarAsync(env, f, f.Admin);
            Assert.Equal((0m, EstadoFactura.Pagada), (factura.Total, factura.Estado));
        }
        finally { await env.VerifyAsync(); }
    }

    [AutorregistroSqlTheory, Trait("Category", "CierreOrdenSql")]
    [InlineData(0)]
    public async Task Cierre_PorImposibilidadTecnicaTrasRechazoDeAmpliacion_ConservaLoAprobado_Y_CobraLoRealizado(int _)
    {
        var env = new AutorregistroSqlEnvironment();
        try
        {
            var f = await CrearAsync(env, EstadoOrden.Diagnostico);
            var p = await PresupuestoCompletoAprobadoAsync(env, f);
            await using (var a = await env.OpenAsync(f.Mecanico))
            {
                Assert.True((await a.Ordenes.IniciarReparacionAsync(f.Orden, f.Mecanico)).Exitoso);
                Assert.True((await a.Presupuestos.AgregarItemAsync(p, f.Mecanico, "Reparación extra", 1, 300m)).Exitoso);
            }
            await DecidirAsync(env, f, await EnviarAsync(env, f, p), false);
            Assert.Equal(EstadoOrden.EnReparacion, await EstadoAsync(env, f.Orden));
            int trabajo;
            await using (var r = await env.OpenAsync())
                trabajo = await r.Db.PresupuestoVersionItems.Where(i => i.PresupuestoVersion.Presupuesto.OrdenTrabajoId == f.Orden && i.Descripcion == "Mano de obra").Select(i => i.Id).FirstAsync();
            await using (var a = await env.OpenAsync(f.Caja))
            {
                var r = await a.Cierres.CerrarCompletoAsync(new CerrarOrdenRequest { OrdenTrabajoId = f.Orden, Motivo = MotivoCierreOrden.AmpliacionRechazadaSinContinuidad,
                    Detalle = "No puede completarse con seguridad", Realizadas = { [trabajo] = 2 }, Utilizadas = { [f.Consumible] = 2 } }, f.Caja);
                Assert.True(r.Exitoso, r.Mensaje);
            }
            var factura = await FacturarAsync(env, f, f.Caja);
            Assert.Equal(540m, factura.Total);          // 2 × 250 realizados + 2 consumibles × 20; la pieza recuperable no se declaró instalada y se reintegra
            Assert.Equal(10, await StockAsync(env, f.Recuperable));
            Assert.Equal(8, await StockAsync(env, f.Consumible));
            await PagarYEntregarAsync(env, f, factura);
        }
        finally { await env.VerifyAsync(); }
    }

    [AutorregistroSqlTheory, Trait("Category", "CierreOrdenSql")]
    [InlineData(0)]
    public async Task Cierre_Autorizacion_SoloAdminYCaja_Y_ValidacionesNoPersistenNada(int _)
    {
        var env = new AutorregistroSqlEnvironment();
        try
        {
            var f = await CrearAsync(env, EstadoOrden.Diagnostico);
            await PresupuestoCompletoAprobadoAsync(env, f);
            var comprometidoAntes = (await StockAsync(env, f.Consumible), await StockAsync(env, f.Recuperable));
            CerrarOrdenRequest Pedido(string? detalle = "Motivo") => new() { OrdenTrabajoId = f.Orden, Motivo = MotivoCierreOrden.ImposibilidadTecnica, Detalle = detalle };
            await using (var a = await env.OpenAsync(f.ClienteUsuario)) Assert.False((await a.Cierres.CerrarCompletoAsync(Pedido(), f.ClienteUsuario)).Exitoso);
            await using (var a = await env.OpenAsync(f.Mecanico)) Assert.False((await a.Cierres.CerrarCompletoAsync(Pedido(), f.Mecanico)).Exitoso);
            await using (var a = await env.OpenAsync(f.Mecanico)) Assert.False((await a.Cierres.ObtenerFormularioAsync(f.Orden, f.Mecanico)).Exitoso);
            await using (var a = await env.OpenAsync(f.Caja))
            {
                Assert.False((await a.Cierres.CerrarCompletoAsync(Pedido(null), f.Caja)).Exitoso);                                   // motivo obligatorio
                Assert.False((await a.Cierres.CerrarCompletoAsync(Pedido(" "), f.Caja)).Exitoso);
                var motivoInvalido = Pedido(); motivoInvalido.Motivo = (MotivoCierreOrden)99;
                Assert.False((await a.Cierres.CerrarCompletoAsync(motivoInvalido, f.Caja)).Exitoso);
                var excedeUtilizada = Pedido(); excedeUtilizada.Utilizadas[f.Consumible] = 3;
                Assert.False((await a.Cierres.CerrarCompletoAsync(excedeUtilizada, f.Caja)).Exitoso);
                var excedeRealizada = Pedido(); excedeRealizada.Realizadas[int.MaxValue] = 1;
                Assert.False((await a.Cierres.CerrarCompletoAsync(excedeRealizada, f.Caja)).Exitoso);
                var negativa = Pedido(); negativa.Utilizadas[f.Consumible] = -1;
                Assert.False((await a.Cierres.CerrarCompletoAsync(negativa, f.Caja)).Exitoso);
                var ajeno = Pedido(); ajeno.Utilizadas[int.MaxValue] = 1;
                Assert.False((await a.Cierres.CerrarCompletoAsync(ajeno, f.Caja)).Exitoso);
                var formulario = await a.Cierres.ObtenerFormularioAsync(f.Orden, f.Caja);
                Assert.True(formulario.Exitoso);
                Assert.Equal(2, formulario.Data!.Materiales.Count);
                Assert.Single(formulario.Data.Trabajos);
            }
            await using (var r = await env.OpenAsync())
                Assert.False(await r.Db.CierresOrden.AnyAsync(c => c.OrdenTrabajoId == f.Orden));
            Assert.Equal(EstadoOrden.Aprobado, await EstadoAsync(env, f.Orden));
            Assert.Equal(comprometidoAntes, (await StockAsync(env, f.Consumible), await StockAsync(env, f.Recuperable)));
            await using (var a = await env.OpenAsync(f.Admin)) Assert.True((await a.Cierres.CerrarCompletoAsync(Pedido(), f.Admin)).Exitoso);
            Assert.Equal(EstadoOrden.Finalizado, await EstadoAsync(env, f.Orden));
        }
        finally { await env.VerifyAsync(); }
    }

    [AutorregistroSqlTheory, Trait("Category", "CierreOrdenSql")]
    [InlineData(0)]
    public async Task Seed_ORDEN_CERRAR_ExisteParaAdminYCaja_NoParaMecanicoNiCliente_YSeIncorporaEnBasesYaSembradas(int _)
    {
        var env = new AutorregistroSqlEnvironment();
        try
        {
            var f = await CrearAsync(env, EstadoOrden.Pendiente);
            await using (var a = await env.OpenAsync())
            {
                var permisos = new MecaniCar360.Services.PermisoService(a.Db);
                Assert.True(await permisos.TienePermisoAsync(f.Admin, "ORDEN_CERRAR"));
                Assert.True(await permisos.TienePermisoAsync(f.Caja, "ORDEN_CERRAR"));
                Assert.False(await permisos.TienePermisoAsync(f.Mecanico, "ORDEN_CERRAR"));
                Assert.False(await permisos.TienePermisoAsync(f.ClienteUsuario, "ORDEN_CERRAR"));
                // Base ya sembrada sin la patente: la siguiente inicialización la incorpora a CAJA una única vez.
                var patente = await a.Db.Patentes.SingleAsync(p => p.Nombre == "ORDEN_CERRAR");
                a.Db.FamiliaPatentes.RemoveRange(a.Db.FamiliaPatentes.Where(fp => fp.PatenteId == patente.Id));
                a.Db.Patentes.Remove(patente);
                await a.Db.SaveChangesAsync();
                InicializadorBD.InicializarSeguridad(a.Db);
                InicializadorBD.InicializarSeguridad(a.Db);
                var familia = await a.Db.Familias.SingleAsync(x => x.Nombre == "ORDENES_CAJA");
                Assert.Equal(1, await a.Db.FamiliaPatentes.CountAsync(fp => fp.FamiliaId == familia.Id && fp.Patente.Nombre == "ORDEN_CERRAR"));
                Assert.Equal(1, await a.Db.Patentes.CountAsync(p => p.Nombre == "ORDEN_CERRAR"));
            }
            await using var b = await env.OpenAsync();
            Assert.True(await new MecaniCar360.Services.PermisoService(b.Db).TienePermisoAsync(f.Caja, "ORDEN_CERRAR"));
        }
        finally { await env.VerifyAsync(); }
    }

    // PR #7, observación 2: un mismo repuesto aprobado en líneas con precios distintos se imputa por línea (Id ascendente).
    [AutorregistroSqlTheory, Trait("Category", "CierreOrdenSql")]
    [InlineData(0, 100.0, 10)]
    [InlineData(1, 200.0, 9)]       // 1 trabajo × 100 + 1 unidad a $100
    [InlineData(2, 350.0, 8)]       // 1 trabajo × 100 + $100 + $150
    public async Task Cierre_RepuestoRepetidoConPreciosDistintos_ImputaCadaUnidadASuLinea(int utilizadas, double esperado, int stockFinal)
    {
        var env = new AutorregistroSqlEnvironment();
        try
        {
            var f = await CrearAsync(env, EstadoOrden.Diagnostico);
            var p = await PresupuestoAsync(env, f, ("Mano de obra", 1, 100m, null), ("Aceite línea A", 1, 100m, f.Consumible), ("Aceite línea B", 1, 150m, f.Consumible));
            await DecidirAsync(env, f, await EnviarAsync(env, f, p), true);
            Assert.Equal(8, await StockAsync(env, f.Consumible));
            await using (var a = await env.OpenAsync(f.Mecanico)) Assert.True((await a.Ordenes.IniciarReparacionAsync(f.Orden, f.Mecanico)).Exitoso);
            int trabajo;
            await using (var r = await env.OpenAsync())
                trabajo = await r.Db.PresupuestoVersionItems.Where(i => i.PresupuestoVersion.Presupuesto.OrdenTrabajoId == f.Orden && i.RepuestoId == null).Select(i => i.Id).SingleAsync();
            await using (var a = await env.OpenAsync(f.Caja))
            {
                var cierre = await a.Cierres.CerrarAsync(new CerrarOrdenRequest { OrdenTrabajoId = f.Orden, Motivo = MotivoCierreOrden.DesistimientoCliente, Detalle = "Cancelación",
                    Realizadas = { [trabajo] = 1 }, Utilizadas = { [f.Consumible] = utilizadas } }, f.Caja);
                Assert.True(cierre.Exitoso, cierre.Mensaje);
            }
            var factura = await FacturarAsync(env, f, f.Caja);
            Assert.Equal((decimal)esperado, factura.Total);
            await using (var r = await env.OpenAsync())
            {
                var lineas = await r.Db.FacturaItems.Where(i => i.FacturaId == factura.Id && i.Descripcion.StartsWith("Aceite")).OrderBy(i => i.Id).ToListAsync();
                Assert.Equal(utilizadas, lineas.Sum(i => i.Cantidad));
                Assert.All(lineas, l => Assert.Equal(l.Descripcion.EndsWith("A") ? 100m : 150m, l.PrecioUnitario));
            }
            Assert.Equal(stockFinal, await StockAsync(env, f.Consumible));      // lo no utilizado se reintegra
        }
        finally { await env.VerifyAsync(); }
    }

    // PR #7, observación 3: faltantes no se interpretan como cero y un cierre inválido no persiste nada.
    [AutorregistroSqlTheory, Trait("Category", "CierreOrdenSql")]
    [InlineData(0)]
    public async Task Cierre_CantidadNoInformada_SeRechazaSinPersistirNada(int _)
    {
        var env = new AutorregistroSqlEnvironment();
        try
        {
            var f = await CrearAsync(env, EstadoOrden.Diagnostico);
            await PresupuestoCompletoAprobadoAsync(env, f);
            var stockAntes = (await StockAsync(env, f.Consumible), await StockAsync(env, f.Recuperable));
            int trabajo;
            await using (var r = await env.OpenAsync())
                trabajo = await r.Db.PresupuestoVersionItems.Where(i => i.PresupuestoVersion.Presupuesto.OrdenTrabajoId == f.Orden && i.RepuestoId == null).Select(i => i.Id).SingleAsync();
            await using (var a = await env.OpenAsync(f.Caja))
            {
                CerrarOrdenRequest Base() => new() { OrdenTrabajoId = f.Orden, Motivo = MotivoCierreOrden.DesistimientoCliente, Detalle = "Cancelación" };
                var sinTrabajo = Base(); sinTrabajo.Utilizadas[f.Consumible] = 0; sinTrabajo.Utilizadas[f.Recuperable] = 0;
                Assert.False((await a.Cierres.CerrarAsync(sinTrabajo, f.Caja)).Exitoso);                     // trabajo no informado
                var nulo = Base(); nulo.Realizadas[trabajo] = null; nulo.Utilizadas[f.Consumible] = 0; nulo.Utilizadas[f.Recuperable] = 0;
                Assert.False((await a.Cierres.CerrarAsync(nulo, f.Caja)).Exitoso);                           // vacío
                var sinMaterial = Base(); sinMaterial.Realizadas[trabajo] = 0; sinMaterial.Utilizadas[f.Consumible] = 1;
                Assert.False((await a.Cierres.CerrarAsync(sinMaterial, f.Caja)).Exitoso);                    // falta un material comprometido
            }
            Assert.Equal(EstadoOrden.Aprobado, await EstadoAsync(env, f.Orden));
            Assert.Equal(stockAntes, (await StockAsync(env, f.Consumible), await StockAsync(env, f.Recuperable)));
            await using (var r = await env.OpenAsync())
            {
                Assert.False(await r.Db.CierresOrden.AnyAsync(c => c.OrdenTrabajoId == f.Orden));
                Assert.False(await r.Db.Facturas.AnyAsync(x => x.OrdenTrabajoId == f.Orden));
            }
            await using (var a = await env.OpenAsync(f.Caja))
            {   // el cero explícito sí es válido
                var cero = new CerrarOrdenRequest { OrdenTrabajoId = f.Orden, Motivo = MotivoCierreOrden.DesistimientoCliente, Detalle = "Cancelación",
                    Realizadas = { [trabajo] = 0 }, Utilizadas = { [f.Consumible] = 0, [f.Recuperable] = 0 } };
                Assert.True((await a.Cierres.CerrarAsync(cero, f.Caja)).Exitoso);
            }
            Assert.Equal(10, await StockAsync(env, f.Consumible));
        }
        finally { await env.VerifyAsync(); }
    }

    // PR #7, observación 1: una versión que reduce el alcance aprobado no puede quedar vigente con la reparación en curso.
    [AutorregistroSqlTheory, Trait("Category", "CierreOrdenSql")]
    [InlineData(0)]
    public async Task Ampliacion_ReduccionPendienteAlIniciarReparacion_SeDescartaYConservaLaAprobada(int _)
    {
        var env = new AutorregistroSqlEnvironment();
        try
        {
            var f = await CrearAsync(env, EstadoOrden.Diagnostico);
            var p = await PresupuestoAsync(env, f, ("Frenos", 1, 100m, null), ("Alineación", 1, 80m, null));
            var v1 = await EnviarAsync(env, f, p);
            await DecidirAsync(env, f, v1, true);
            int alineacion;
            await using (var r = await env.OpenAsync())
                alineacion = await r.Db.PresupuestoItems.Where(i => i.PresupuestoId == p && i.Descripcion == "Alineación").Select(i => i.Id).SingleAsync();
            await using (var a = await env.OpenAsync(f.Mecanico)) Assert.True((await a.Presupuestos.EliminarItemAsync(p, alineacion, f.Mecanico)).Exitoso);
            var v2 = await EnviarAsync(env, f, p);            // antes de iniciar la reparación se admite reducir
            await using (var a = await env.OpenAsync(f.Mecanico)) Assert.True((await a.Ordenes.IniciarReparacionAsync(f.Orden, f.Mecanico)).Exitoso);
            await using (var r = await env.OpenAsync())
            {
                var version2 = await r.Db.PresupuestoVersiones.AsNoTracking().SingleAsync(v => v.Id == v2);
                Assert.Equal(EstadoPresupuestoVersion.Rechazado, version2.Decision);          // no queda pendiente bloqueando la finalización
                var presupuesto = await r.Db.Presupuestos.AsNoTracking().Include(x => x.Items).SingleAsync(x => x.Id == p);
                Assert.Equal(EstadoPresupuesto.Aprobado, presupuesto.Estado);
                Assert.Equal(2, presupuesto.Items.Count);                                      // el borrador vuelve a la versión aprobada
                Assert.Equal(EstadoPresupuestoVersion.Aprobado, (await r.Db.PresupuestoVersiones.AsNoTracking().SingleAsync(v => v.Id == v1)).Decision);
            }
            Assert.Equal(EstadoOrden.EnReparacion, await EstadoAsync(env, f.Orden));
            // Defensa en profundidad: aun si una reducción llegara a quedar pendiente, no puede aprobarse.
            await using (var a = await env.OpenAsync())
            {
                await a.Db.PresupuestoVersiones.Where(v => v.Id == v2).ExecuteUpdateAsync(s => s.SetProperty(v => v.Decision, EstadoPresupuestoVersion.Pendiente).SetProperty(v => v.FechaDecision, (DateTime?)null));
                await a.Db.Presupuestos.Where(x => x.Id == p).ExecuteUpdateAsync(s => s.SetProperty(x => x.Estado, EstadoPresupuesto.Pendiente));
            }
            await using (var a = await env.OpenAsync(f.ClienteUsuario))
                Assert.False((await a.Presupuestos.AprobarAsync(v2, f.ClienteUsuario)).Exitoso);
            await using (var r = await env.OpenAsync())
                Assert.Equal(EstadoPresupuestoVersion.Pendiente, (await r.Db.PresupuestoVersiones.AsNoTracking().SingleAsync(v => v.Id == v2)).Decision);
            await using (var a = await env.OpenAsync(f.ClienteUsuario)) Assert.True((await a.Presupuestos.RechazarAsync(v2, f.ClienteUsuario, "No se autoriza")).Exitoso);
        }
        finally { await env.VerifyAsync(); }
    }

    // Regla de negocio: los consumibles del diagnóstico son independientes del material de reparación autorizado.
    [AutorregistroSqlTheory, Trait("Category", "CierreOrdenSql")]
    [InlineData(0)]
    public async Task Diagnostico_ConsumibleManual_NoSeImputaAlPresupuesto_NiSeFacturaNiSeReintegraAlCancelar(int _)
    {
        var env = new AutorregistroSqlEnvironment();
        try
        {
            var f = await CrearAsync(env, EstadoOrden.Diagnostico);
            await using (var a = await env.OpenAsync(f.Admin))
            {
                Assert.True((await a.Ordenes.ActualizarCostoDiagnosticoAsync(f.Orden, 100m, f.Admin)).Exitoso);
                Assert.True((await a.Stock.RegistrarSalidaAsync(f.Consumible, 1, f.Admin, "consumible del diagnóstico", f.Orden, Guid.NewGuid())).Exitoso);
            }
            Assert.Equal(9, await StockAsync(env, f.Consumible));
            var p = await PresupuestoAsync(env, f, ("Mano de obra", 1, 250m, null), ("Aceite", 2, 20m, f.Consumible));
            await DecidirAsync(env, f, await EnviarAsync(env, f, p), true);
            Assert.Equal(7, await StockAsync(env, f.Consumible));      // 1 del diagnóstico + 2 de la reparación autorizada
            await using (var a = await env.OpenAsync(f.Mecanico)) Assert.True((await a.Ordenes.IniciarReparacionAsync(f.Orden, f.Mecanico)).Exitoso);
            int trabajo;
            await using (var r = await env.OpenAsync())
                trabajo = await r.Db.PresupuestoVersionItems.Where(i => i.PresupuestoVersion.Presupuesto.OrdenTrabajoId == f.Orden && i.RepuestoId == null).Select(i => i.Id).SingleAsync();
            await using (var a = await env.OpenAsync(f.Caja))
            {
                var formulario = await a.Cierres.ObtenerFormularioAsync(f.Orden, f.Caja);
                Assert.Equal(2, formulario.Data!.Materiales.Single().Comprometida);                  // sólo el material de reparación
                var exceso = new CerrarOrdenRequest { OrdenTrabajoId = f.Orden, Motivo = MotivoCierreOrden.DesistimientoCliente, Detalle = "Cancelación",
                    Realizadas = { [trabajo] = 0 }, Utilizadas = { [f.Consumible] = 3 } };
                Assert.False((await a.Cierres.CerrarAsync(exceso, f.Caja)).Exitoso);                 // más de lo autorizado: no se factura
                var cierre = new CerrarOrdenRequest { OrdenTrabajoId = f.Orden, Motivo = MotivoCierreOrden.DesistimientoCliente, Detalle = "Cancelación",
                    Realizadas = { [trabajo] = 0 }, Utilizadas = { [f.Consumible] = 1 } };
                Assert.True((await a.Cierres.CerrarAsync(cierre, f.Caja)).Exitoso);
            }
            Assert.Equal(8, await StockAsync(env, f.Consumible));      // se reintegra 1 de reparación; el del diagnóstico permanece consumido
            var factura = await FacturarAsync(env, f, f.Caja);
            Assert.Equal(120m, factura.Total);                         // diagnóstico (una vez) + 1 aceite autorizado × 20
            Assert.Equal(1, factura.Items.Count(i => i.Descripcion.StartsWith("Diagnóstico")));
        }
        finally { await env.VerifyAsync(); }
    }

    // Regresión (PR #7, 2.ª revisión): el reintegro debe calcular el neto por lote solo con el material de reparación. Un egreso manual
    // posterior (otro lote) no puede desviar el reintegro hacia el lote equivocado.
    [AutorregistroSqlTheory, Trait("Category", "CierreOrdenSql")]
    [InlineData(0)]
    public async Task Reintegro_ConEgresoManualPosterior_VuelveAlLoteDeLaAprobacion(int _)
    {
        var env = new AutorregistroSqlEnvironment();
        try
        {
            var f = await CrearAsync(env, EstadoOrden.Diagnostico);
            int repuesto, loteA, loteB;
            await using (var s = await env.OpenAsync())
            {
                var db = s.Db;
                var oferta = await db.ProveedorRepuestos.AsNoTracking().FirstAsync(o => o.RepuestoId == f.Consumible);
                var r = new Repuesto { SKU = Guid.NewGuid().ToString("N")[..30], Nombre = "Dos lotes " + f.Label, PrecioVenta = 50m, StockActual = 2, StockMinimo = 0 };
                var o2 = new ProveedorRepuesto { Repuesto = r, ProveedorId = oferta.ProveedorId, PrecioCompraActual = 5m };
                var a = new LoteRepuesto { Repuesto = r, ProveedorRepuesto = o2, CodigoLote = Guid.NewGuid().ToString("N"), CantidadIngresada = 1, CantidadDisponible = 1, PrecioCompra = 5m, FechaIngreso = DateTime.UtcNow.AddDays(-3) };
                var b = new LoteRepuesto { Repuesto = r, ProveedorRepuesto = o2, CodigoLote = Guid.NewGuid().ToString("N"), CantidadIngresada = 1, CantidadDisponible = 1, PrecioCompra = 5m, FechaIngreso = DateTime.UtcNow.AddDays(-1) };
                db.LotesRepuesto.AddRange(a, b);
                await db.SaveChangesAsync();
                repuesto = r.Id; loteA = a.Id; loteB = b.Id;
            }
            var p = await PresupuestoAsync(env, f, ("Pieza", 1, 50m, repuesto));
            await DecidirAsync(env, f, await EnviarAsync(env, f, p), true);          // la aprobación egresa 1 unidad del lote A (el más antiguo)
            await using (var a = await env.OpenAsync(f.Admin))
                Assert.True((await a.Stock.RegistrarSalidaAsync(repuesto, 1, f.Admin, "consumo interno", f.Orden, Guid.NewGuid())).Exitoso);   // egreso manual: lote B
            await using (var r = await env.OpenAsync())
            {
                Assert.Equal((0, 0), (await r.Db.LotesRepuesto.Where(l => l.Id == loteA).Select(l => l.CantidadDisponible).SingleAsync(),
                    await r.Db.LotesRepuesto.Where(l => l.Id == loteB).Select(l => l.CantidadDisponible).SingleAsync()));
            }
            await using (var a = await env.OpenAsync(f.Caja))
            {
                var cierre = new CerrarOrdenRequest { OrdenTrabajoId = f.Orden, Motivo = MotivoCierreOrden.DesistimientoCliente, Detalle = "Desistimiento con cero unidades utilizadas" };
                cierre.Utilizadas[repuesto] = 0;
                var resultado = await a.Cierres.CerrarCompletoAsync(cierre, f.Caja);
                Assert.True(resultado.Exitoso, resultado.Mensaje);
            }
            await using (var r = await env.OpenAsync())
            {
                Assert.Equal(1, await r.Db.LotesRepuesto.Where(l => l.Id == loteA).Select(l => l.CantidadDisponible).SingleAsync());   // vuelve al lote de la aprobación
                Assert.Equal(0, await r.Db.LotesRepuesto.Where(l => l.Id == loteB).Select(l => l.CantidadDisponible).SingleAsync());   // el egreso manual sigue descontado
                Assert.Equal(1, await StockAsync(env, repuesto));
                var reintegros = await r.Db.MovimientosStock.Include(m => m.Lotes).Where(m => m.OrdenTrabajoId == f.Orden && m.RepuestoId == repuesto &&
                    m.Tipo == TipoMovimientoStock.ReintegroOrdenTrabajo).ToListAsync();
                var unico = Assert.Single(reintegros);
                var detalle = Assert.Single(unico.Lotes);
                Assert.Equal((loteA, 1), (detalle.LoteRepuestoId, detalle.Cantidad));
                Assert.Equal(2, await r.Db.MovimientosStock.CountAsync(m => m.OrdenTrabajoId == f.Orden && m.RepuestoId == repuesto && m.Tipo == TipoMovimientoStock.EgresoOrdenTrabajo));
            }
        }
        finally { await env.VerifyAsync(); }
    }
}

internal static class CierreOrdenSqlExtensiones
{
    // Las solicitudes de las pruebas omiten las cantidades en cero: se completan explícitamente (el servicio exige cada cantidad).
    public static async Task<ServiceResult> CerrarCompletoAsync(this CierreOrdenService servicio, CerrarOrdenRequest solicitud, int usuario)
    {
        var formulario = await servicio.ObtenerFormularioAsync(solicitud.OrdenTrabajoId, usuario);
        if (formulario.Exitoso)
        {
            foreach (var t in formulario.Data!.Trabajos) solicitud.Realizadas.TryAdd(t.ItemId, 0);
            foreach (var m in formulario.Data!.Materiales) solicitud.Utilizadas.TryAdd(m.RepuestoId, 0);
        }
        return await servicio.CerrarAsync(solicitud, usuario);
    }
}
