using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MecaniCar360.Concurrency;

public sealed partial class SqlConcurrencyTests
{
    [SqlConcurrencyTheory, Trait("Category","SqlConcurrency"), Trait("Security","CATALOGOS")]
    [InlineData(false)] [InlineData(true)]
    public async Task Catalogos_PresupuestoManualMixtoStockFactura(bool mixed)
    {
        var env=new ConcurrencyEnvironment("CATALOGOS");
        var f=await PrepareStock(env);
        int admin,client,budget,version;
        int brands,models,parts;
        await using(var setup=await env.OpenAsync())
        {
            var order=await setup.Db.OrdenesTrabajo.Include(o=>o.IngresoVehiculo).ThenInclude(i=>i.Turno).SingleAsync(o=>o.Id==f.Orden);
            admin=order.IngresoVehiculo.Turno.CreadoPorUsuarioId;
            client=await setup.Db.Usuarios.Where(u=>u.PersonaId==order.IngresoVehiculo.Turno.ClienteId).Select(u=>u.Id).SingleAsync();
            order.MecanicoId=await setup.Db.PersonaRoles.Where(p=>p.Persona.Apellido==f.Label && p.Rol.Nombre=="MECANICO").Select(p=>p.PersonaId).FirstAsync();
            order.EstadoActual=EstadoOrden.Diagnostico;
            setup.Db.Diagnosticos.Add(new Diagnostico { OrdenTrabajoId=f.Orden,DescripcionActual=f.Label,FechaUltimaModificacion=DateTime.Now });
            await setup.Db.SaveChangesAsync();
            brands=await setup.Db.Marcas.CountAsync(); models=await setup.Db.Modelos.CountAsync(); parts=await setup.Db.Repuestos.CountAsync();
        }
        await using(var actor=await env.OpenAsync(admin))
        {
            var created=await actor.Presupuestos.CrearAsync(f.Orden,admin); Assert.True(created.Exitoso,created.Mensaje);
            budget=await actor.Db.Presupuestos.Where(p=>p.OrdenTrabajoId==f.Orden).Select(p=>p.Id).SingleAsync();
            var manual=await actor.Presupuestos.AgregarItemAsync(budget,admin,"Trabajo manual "+f.Label,2,10m);
            Assert.True(manual.Exitoso,manual.Mensaje);
            if(mixed)
            {
                // No compatibility relation: advisory filtering must not gate approval.
                var part=await actor.Presupuestos.AgregarItemAsync(budget,admin,"Repuesto "+f.Label,2,20m,f.Repuesto);
                Assert.True(part.Exitoso,part.Mensaje);
            }
        }
        await using(var read=await env.OpenAsync())
        {
            Assert.Equal(15,await read.Db.Repuestos.Where(p=>p.Id==f.Repuesto).Select(p=>p.StockActual).SingleAsync());
            Assert.False(await read.Db.MovimientosStock.AnyAsync(m=>m.RepuestoId==f.Repuesto));
            Assert.Equal(brands,await read.Db.Marcas.CountAsync()); Assert.Equal(models,await read.Db.Modelos.CountAsync()); Assert.Equal(parts,await read.Db.Repuestos.CountAsync());
            var items=await read.Db.PresupuestoItems.Where(i=>i.PresupuestoId==budget).ToListAsync();
            Assert.Equal(mixed?2:1,items.Count); Assert.Single(items,i=>i.RepuestoId==null);
            Assert.Equal(mixed?60m:20m,items.Sum(i=>i.Subtotal));
        }
        await using(var actor=await env.OpenAsync(admin))
        {
            var sent=await actor.Presupuestos.EnviarAprobacionAsync(budget,admin); Assert.True(sent.Exitoso,sent.Mensaje);
            version=await actor.Db.PresupuestoVersiones.Where(v=>v.PresupuestoId==budget).Select(v=>v.Id).SingleAsync();
            Assert.False((await actor.Facturas.EmitirAsync(f.Orden,admin)).Exitoso);
        }
        await using(var actor=await env.OpenAsync(client))
        {
            var approved=await actor.Presupuestos.AprobarAsync(version,client); Assert.True(approved.Exitoso,approved.Mensaje);
        }
        await using(var read=await env.OpenAsync())
        {
            Assert.Equal(mixed?13:15,await read.Db.Repuestos.Where(p=>p.Id==f.Repuesto).Select(p=>p.StockActual).SingleAsync());
            Assert.Equal(mixed?3:5,await read.Db.LotesRepuesto.Where(l=>l.Id==f.Primero).Select(l=>l.CantidadDisponible).SingleAsync());
            Assert.Equal(10,await read.Db.LotesRepuesto.Where(l=>l.Id==f.Segundo).Select(l=>l.CantidadDisponible).SingleAsync());
            Assert.Equal(mixed?1:0,await read.Db.MovimientosStock.CountAsync(m=>m.RepuestoId==f.Repuesto));
        }
        await using(var actor=await env.OpenAsync(admin))
        {
            var start=await actor.Ordenes.IniciarReparacionAsync(f.Orden,admin); Assert.True(start.Exitoso,start.Mensaje);
            var finish=await actor.Ordenes.FinalizarAsync(f.Orden,admin,1); Assert.True(finish.Exitoso,finish.Mensaje);
            // Later catalog price/name changes must not change the approved snapshot.
            var part=await actor.Db.Repuestos.SingleAsync(p=>p.Id==f.Repuesto); part.Nombre="Cambio posterior "+f.Label; part.PrecioVenta=99;
            await actor.Db.SaveChangesAsync();
            var invoice=await actor.Facturas.EmitirAsync(f.Orden,admin); Assert.True(invoice.Exitoso,invoice.Mensaje);
            Assert.False((await actor.Facturas.EmitirAsync(f.Orden,admin)).Exitoso);
        }
        await using(var read=await env.OpenAsync())
        {
            var approved=await read.Db.PresupuestoVersiones.Include(v=>v.Items).SingleAsync(v=>v.Id==version);
            var invoice=await read.Db.Facturas.Include(f=>f.Items).SingleAsync(invoice=>invoice.OrdenTrabajoId==f.Orden);
            Assert.Equal(version,invoice.PresupuestoVersionOrigenId); Assert.Equal(mixed?60m:20m,invoice.Total);
            Assert.Equal(approved.Total,invoice.Total);
            Assert.Equal(approved.Items.OrderBy(i=>i.Descripcion).Select(i=>(i.Descripcion,i.Cantidad,i.PrecioUnitario)),
                invoice.Items.OrderBy(i=>i.Descripcion).Select(i=>(i.Descripcion,i.Cantidad,i.PrecioUnitario)));
        }
        await env.VerifyAsync();
    }
}
