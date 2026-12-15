using MecaniCar360.Data;
using MecaniCar360.Models;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MecaniCar360.Concurrency;

// Procedimiento de retirada de la patente TURNO_CONFIRMAR en una base ya sembrada (base descartable).
public sealed class SeedPatenteRetiradaSqlTests
{
    [AutorregistroSqlTheory, Trait("Category", "AutorregistroSql")]
    [InlineData(0)]
    public async Task RetiraPatenteYAsociacionesYEsIdempotente(int _)
    {
        var env = new AutorregistroSqlEnvironment();
        try
        {
            await using (var s = await env.OpenAsync())
            {
                var db = s.Db;
                var familia = await db.Familias.SingleAsync(f => f.Nombre == "TURNOS");
                var otras = await db.FamiliaPatentes.CountAsync(fp => fp.FamiliaId == familia.Id);
                var patente = await db.Patentes.SingleOrDefaultAsync(p => p.Nombre == "TURNO_CONFIRMAR");
                if (patente == null) { patente = new Patente { Nombre = "TURNO_CONFIRMAR", Activo = true }; db.Patentes.Add(patente); }
                db.FamiliaPatentes.Add(new FamiliaPatente { Familia = familia, Patente = patente });
                await db.SaveChangesAsync();
                Assert.Equal(otras + 1, await db.FamiliaPatentes.CountAsync(fp => fp.FamiliaId == familia.Id));

                InicializadorBD.InicializarSeguridad(db);
                InicializadorBD.InicializarSeguridad(db);   // idempotente

                Assert.False(await db.Patentes.AnyAsync(p => p.Nombre == "TURNO_CONFIRMAR"));
                Assert.Equal(otras, await db.FamiliaPatentes.CountAsync(fp => fp.FamiliaId == familia.Id));
                Assert.True(await db.Patentes.AnyAsync(p => p.Nombre == "TURNO_MODIFICAR"));
            }
        }
        finally { await env.VerifyAsync(); }
    }
}
