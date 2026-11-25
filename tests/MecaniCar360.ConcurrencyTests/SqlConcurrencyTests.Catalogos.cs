using System.Security.Cryptography;
using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MecaniCar360.Concurrency;

public sealed partial class SqlConcurrencyTests
{
    private static string CatalogPatent() => "ZX"+RandomNumberGenerator.GetInt32(100,1000)+
        (char)('A'+RandomNumberGenerator.GetInt32(26))+(char)('A'+RandomNumberGenerator.GetInt32(26));
    private static async Task<(ConcurrencyFixtures F,int Part,int Brand,int Model)> CatalogFixture(ConcurrencyEnvironment env)
    {
        var f=await ConcurrencyFixtures.CreateAsync(env);
        await using var s=await env.OpenAsync();
        var v=await s.Db.Vehiculos.SingleAsync(x=>x.Id==f.Vehicles[0]);
        var part=new Repuesto { SKU=Guid.NewGuid().ToString("N")[..30],Nombre=f.Label,PrecioVenta=20 };
        s.Db.Repuestos.Add(part); await s.Db.SaveChangesAsync();
        return(f,part.Id,v.MarcaId!.Value,v.ModeloId!.Value);
    }
    [SqlConcurrencyTheory, Trait("Category","SqlConcurrency"), Trait("Security","CATALOGOS")]
    [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public async Task Catalogos_VehiculoTresCombinaciones(int mode)
    {
        var env=new ConcurrencyEnvironment("CATALOGOS"); var f=await CatalogFixture(env);
        await using var read=await env.OpenAsync();
        var brands=await read.Db.Marcas.CountAsync(); var models=await read.Db.Modelos.CountAsync();
        var vehicle=new Vehiculo { Patente=CatalogPatent(),Anio=2024,
            MarcaId=mode==2?null:f.Brand,ModeloId=mode==0?f.Model:null,
            MarcaManual=mode==2?f.F.Label:null,ModeloManual=mode==0?null:f.F.Label };
        await using(var actor=await env.OpenAsync(f.F.Admin))
        {
            var result=await actor.Vehiculos.CrearAsync(vehicle,f.F.Admin);
            Assert.True(result.Exitoso,result.Mensaje);
        }
        var persisted=await read.Db.Vehiculos.AsNoTracking().SingleAsync(v=>v.Id==vehicle.Id);
        Assert.Equal(vehicle.MarcaId,persisted.MarcaId); Assert.Equal(vehicle.ModeloId,persisted.ModeloId);
        Assert.Equal(vehicle.MarcaManual,persisted.MarcaManual); Assert.Equal(vehicle.ModeloManual,persisted.ModeloManual);
        Assert.Equal(brands,await read.Db.Marcas.CountAsync()); Assert.Equal(models,await read.Db.Modelos.CountAsync());
        await env.VerifyAsync();
    }
    [SqlConcurrencyTheory, Trait("Category","SqlConcurrency"), Trait("Security","CATALOGOS")]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public async Task Catalogos_CheckRechazaSQL(int mode)
    {
        var env=new ConcurrencyEnvironment("CATALOGOS"); var f=await CatalogFixture(env);
        var before=await ConcurrencyFixtures.SnapshotAsync(env);
        await using(var actor=await env.OpenAsync(f.F.Admin))
        {
            // Deliberately bypass MVC/service validation to exercise the real SQL CHECK.
            var vehicle=new Vehiculo { Patente=CatalogPatent(),Anio=2024 };
            switch(mode)
            {
                case 0: break; // all references absent
                case 1: vehicle.ModeloId=f.Model; vehicle.MarcaManual="Manual"; break;
                case 2: vehicle.MarcaId=f.Brand; vehicle.ModeloId=f.Model; vehicle.MarcaManual="Contradictory"; break;
                case 3: vehicle.MarcaId=f.Brand; vehicle.ModeloId=f.Model; vehicle.ModeloManual="Contradictory"; break;
                case 4: vehicle.MarcaId=f.Brand; vehicle.ModeloManual="   "; break;
                case 5: vehicle.MarcaManual="Manual"; vehicle.ModeloManual="   "; break;
            }
            actor.Db.Vehiculos.Add(vehicle);
            var ex=await Assert.ThrowsAsync<DbUpdateException>(()=>actor.Db.SaveChangesAsync());
            var sql=Assert.IsType<SqlException>(ex.InnerException);
            Assert.Equal(547,sql.Number); Assert.Contains("CK_Vehiculos_ReferenciaCatalogoManual",sql.Message);
        }
        Assert.Equal(before,await ConcurrencyFixtures.SnapshotAsync(env)); await env.VerifyAsync();
    }
    [SqlConcurrencyTheory, Trait("Category","SqlConcurrency"), Trait("Security","CATALOGOS")]
    [InlineData("duplicate")] [InlineData("part")] [InlineData("model")]
    public async Task Catalogos_CompatibilidadRestriccionesSQL(string mode)
    {
        var env=new ConcurrencyEnvironment("CATALOGOS"); var f=await CatalogFixture(env);
        await using(var actor=await env.OpenAsync(f.F.Admin))
            Assert.True((await actor.Stock.CambiarCompatibilidadAsync(f.Part,f.Model,true,f.F.Admin)).Exitoso);
        var before=await ConcurrencyFixtures.SnapshotAsync(env);
        await using(var actor=await env.OpenAsync())
        {
            actor.Db.RepuestoModelosCompatibles.Add(new RepuestoModeloCompatible {
                RepuestoId=mode=="part"?-1:f.Part,ModeloId=mode=="model"?-1:f.Model });
            var ex=await Assert.ThrowsAsync<DbUpdateException>(()=>actor.Db.SaveChangesAsync());
            var sql=Assert.IsType<SqlException>(ex.InnerException);
            Assert.Equal(mode=="duplicate"?2627:547,sql.Number);
            Assert.Contains(mode=="duplicate"?"PK_RepuestoModeloCompatible":mode=="part"?
                "FK_RepuestoModeloCompatible_Repuestos_RepuestoId":"FK_RepuestoModeloCompatible_Modelos_ModeloId",sql.Message);
        }
        Assert.Equal(before,await ConcurrencyFixtures.SnapshotAsync(env)); await env.VerifyAsync();
    }
    [SqlConcurrencyTheory, Trait("Category","SqlConcurrency"), Trait("Security","CATALOGOS")]
    [InlineData(true)] [InlineData(false)]
    public async Task Catalogos_CompatibilidadConcurrente(bool add)
    {
        var env=new ConcurrencyEnvironment("CATALOGOS"); var f=await CatalogFixture(env);
        if(!add)
        {
            await using var actor=await env.OpenAsync(f.F.Admin);
            Assert.True((await actor.Stock.CambiarCompatibilidadAsync(f.Part,f.Model,true,f.F.Admin)).Exitoso);
        }
        var (a,b)=await Race(env,f.F.Admin,f.F.Admin,"Repuestos",
            async s=>Outcome.From(await s.Stock.CambiarCompatibilidadAsync(f.Part,f.Model,add,f.F.Admin)),
            async s=>Outcome.From(await s.Stock.CambiarCompatibilidadAsync(f.Part,f.Model,add,f.F.Admin)));
        Assert.True(a.Success,a.Message); Assert.True(b.Success,b.Message);
        await using var read=await env.OpenAsync();
        Assert.Equal(add?1:0,await read.Db.RepuestoModelosCompatibles.CountAsync(x=>x.RepuestoId==f.Part));
        var action=add?"COMPATIBILIDAD_REPUESTO_AGREGADA":"COMPATIBILIDAD_REPUESTO_RETIRADA";
        var audit=Assert.Single(await read.Db.Auditorias.Where(x=>x.Entidad=="RepuestoModeloCompatible" && x.EntidadId==f.Part && x.Accion==action).ToListAsync());
        Assert.Equal(f.F.Admin,audit.UsuarioId); Assert.Equal($"Modelo #{f.Model}.",audit.Descripcion);
        await env.VerifyAsync();
    }
    [SqlConcurrencyTheory, Trait("Category","SqlConcurrency"), Trait("Security","CATALOGOS")]
    [InlineData(true)] [InlineData(false)]
    public async Task Catalogos_CompatibilidadAuditoriaRollback(bool add)
    {
        var env=new ConcurrencyEnvironment("CATALOGOS"); var f=await CatalogFixture(env);
        if(!add)
        {
            await using var actor=await env.OpenAsync(f.F.Admin);
            Assert.True((await actor.Stock.CambiarCompatibilidadAsync(f.Part,f.Model,true,f.F.Admin)).Exitoso);
        }
        var before=await ConcurrencyFixtures.SnapshotAsync(env);
        var evidence=new WriteEvidence(); var failure=new FailBeforeCommit(evidence);
        await using(var actor=await env.OpenAsync(f.F.Admin,evidence,failure))
            await Assert.ThrowsAsync<InjectedPersistenceFailure>(()=>actor.Stock.CambiarCompatibilidadAsync(f.Part,f.Model,add,f.F.Admin));
        Assert.True(failure.Fired && evidence.Written && evidence.IntegrityMaintained);
        Assert.Equal(before,await ConcurrencyFixtures.SnapshotAsync(env)); await env.VerifyAsync();
    }
    [SqlConcurrencyTheory, Trait("Category","SqlConcurrency"), Trait("Security","CATALOGOS")]
    [InlineData("MECANICO")] [InlineData("CLIENTE")] [InlineData("STOCK")] [InlineData("ADMIN_INACTIVO")]
    public async Task Catalogos_CompatibilidadExigeAdminEfectivo(string role)
    {
        var env=new ConcurrencyEnvironment("CATALOGOS"); var f=await CatalogFixture(env); int actorId;
        await using(var setup=await env.OpenAsync())
        {
            actorId=role=="MECANICO"?f.F.Mechanic1:role=="CLIENTE"?
                await setup.Db.Usuarios.Where(x=>x.PersonaId==f.F.Client).Select(x=>x.Id).SingleAsync():f.F.Admin;
            if(role=="STOCK")
            {
                var personId=await setup.Db.Usuarios.Where(u=>u.Id==actorId).Select(u=>u.PersonaId).SingleAsync();
                var assigned=await setup.Db.PersonaRoles.SingleAsync(x=>x.PersonaId==personId && x.FechaBaja==null);
                assigned.FechaBaja=DateTime.Now;
                setup.Db.PersonaRoles.Add(new PersonaRol { PersonaId=personId,
                    RolId=await setup.Db.Roles.Where(r=>r.Nombre=="STOCK").Select(r=>r.Id).SingleAsync() });
                await setup.Db.SaveChangesAsync();
            }
            if(role=="ADMIN_INACTIVO") { (await setup.Db.Usuarios.SingleAsync(x=>x.Id==actorId)).Activo=false; await setup.Db.SaveChangesAsync(); }
        }
        var before=await ConcurrencyFixtures.SnapshotAsync(env);
        await using(var actor=await env.OpenAsync(actorId))
        {
            var part = new Repuesto { Id=f.Part,SKU="DENIED",Nombre=f.F.Label,PrecioVenta=20 };
            Assert.False((await actor.Stock.CrearRepuestoAsync(part,actorId)).Exitoso);
            Assert.False((await actor.Stock.EditarRepuestoAsync(part,actorId)).Exitoso);
            Assert.False((await actor.Stock.CambiarEstadoAsync(f.Part,actorId)).Exitoso);
            Assert.False((await actor.Marcas.CrearAsync(new Marca { Nombre=f.F.Label+" denied" },actorId)).Exitoso);
            Assert.False((await actor.Modelos.CrearAsync(new Modelo { Nombre=f.F.Label+" denied",MarcaId=f.Brand },actorId)).Exitoso);
            foreach(var add in new[]{true,false})
            {
                var result=await actor.Stock.CambiarCompatibilidadAsync(f.Part,f.Model,add,actorId);
                Assert.False(result.Exitoso); Assert.Equal("Acceso denegado.",result.Mensaje);
            }
        }
        Assert.Equal(before,await ConcurrencyFixtures.SnapshotAsync(env)); await env.VerifyAsync();
    }
    [SqlConcurrencyTheory, Trait("Category","SqlConcurrency"), Trait("Security","CATALOGOS")]
    [InlineData("legacy")]
    public async Task Catalogos_VehiculoAnteriorConservado(string scenario)
    {
        Assert.Equal("legacy",scenario);
        var env=new ConcurrencyEnvironment("CATALOGOS"); await using var read=await env.OpenAsync();
        var v=await read.Db.Vehiculos.Include(v=>v.Marca).Include(v=>v.Modelo).SingleAsync(v=>v.Patente=="ZZ999ZZ");
        Assert.Equal("TEST_MIGRATION_"+env.Guard.RunId,v.Marca!.Nombre);
        Assert.Equal(v.MarcaId,v.Modelo!.MarcaId); Assert.Equal(v.Marca.Nombre,v.Modelo.Nombre);
        Assert.Null(v.MarcaManual); Assert.Null(v.ModeloManual); Assert.Equal(123,v.Kilometraje); Assert.Equal(2024,v.Anio);
        await env.VerifyAsync();
    }
    [SqlConcurrencyTheory, Trait("Category","SqlConcurrency"), Trait("Security","CATALOGOS")]
    [InlineData("exact-model")]
    public async Task Catalogos_SeleccionInformativaExacta(string scenario)
    {
        Assert.Equal("exact-model",scenario);
        var env=new ConcurrencyEnvironment("CATALOGOS"); var f=await CatalogFixture(env);
        int otherModel;
        await using(var setup=await env.OpenAsync())
        {
            var other=new Modelo { Nombre=f.F.Label+" otro",MarcaId=f.Brand };
            setup.Db.Modelos.Add(other); await setup.Db.SaveChangesAsync(); otherModel=other.Id;
        }
        await using(var actor=await env.OpenAsync(f.F.Admin))
            Assert.True((await actor.Stock.CambiarCompatibilidadAsync(f.Part,f.Model,true,f.F.Admin)).Exitoso);
        await using(var actor=await env.OpenAsync(f.F.Mechanic1))
        {
            var exact=await actor.Stock.ObtenerRepuestosCompatiblesAsync(f.F.Mechanic1,f.Model);
            Assert.True(exact.Exitoso,exact.Mensaje); Assert.Equal(f.Part,Assert.Single(exact.Data!).Id);
            foreach(var model in new int?[]{otherModel,null})
            {
                var empty=await actor.Stock.ObtenerRepuestosCompatiblesAsync(f.F.Mechanic1,model);
                Assert.True(empty.Exitoso,empty.Mensaje); Assert.Empty(empty.Data!);
            }
        }
        await env.VerifyAsync();
    }

}
