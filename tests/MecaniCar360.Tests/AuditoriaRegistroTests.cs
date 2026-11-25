using System.Reflection;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Xunit;

namespace MecaniCar360.Tests;
// Dobles locales de persistencia/transacción: no abren SQL ni prueban DVH/DVV real.
public class AuditoriaRegistroTests
{
    private static Task Guardar(MecaniCarContext db, object e, string accion, bool nueva, int actor=7) =>
        (Task)typeof(AuditoriaService).GetMethod("GuardarCambioAsync",BindingFlags.Instance|BindingFlags.NonPublic)!
            .Invoke(AuditoriaConsultaTests.Servicio(db),new object[]{e,accion,actor,nueva})!;
    [Theory]
    [InlineData("Marca")] [InlineData("Modelo")] [InlineData("Vehiculo")]
    public async Task AltaObtieneIdYGuardaEventoAntesDeCommit(string tipo)
    {
        using var db=new Memoria();
        object e=tipo switch { "Marca"=>new Marca { Nombre="Prueba" },"Modelo"=>new Modelo { Nombre="Prueba",MarcaId=1 },_=>new Vehiculo { Patente="FICTICIO",Anio=2026 } };
        db.Add(e);
        await Guardar(db,e,tipo=="Marca"?"MARCA_CREADA":tipo.ToUpperInvariant()+"_CREADO",true);
        var a=Assert.Single(db.Eventos);
        Assert.Equal(100,a.EntidadId);Assert.Equal(7,a.UsuarioId);Assert.Equal(tipo,a.Entidad);
        Assert.Equal(2,db.Guardados);Assert.True(db.Fachada.Ultima!.Confirmada);Assert.True(db.Fachada.Ultima.Liberada);
    }
    [Theory]
    [InlineData(1)] [InlineData(2)]
    public async Task FalloNoConfirmaTransaccionYLiberaSuPropiedad(int falla)
    {
        using var db=new Memoria { FallarEn=falla };var m=new Marca { Nombre="Prueba" };db.Add(m);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>Guardar(db,m,"MARCA_CREADA",true));
        Assert.False(db.Fachada.Ultima!.Confirmada);Assert.True(db.Fachada.Ultima.Liberada);
    }
    [Fact]
    public async Task ReutilizaTransaccionExternaSinConfirmarlaNiDisponerla()
    {
        using var db=new Memoria();var externa=new Transaccion();db.Fachada.Externa=externa;
        var m=new Marca { Id=3,Nombre="Antes" };db.Attach(m);m.Nombre="Después";
        await Guardar(db,m,"MARCA_MODIFICADA",false);
        Assert.False(externa.Confirmada);Assert.False(externa.Liberada);Assert.Equal(1,db.Guardados);
        Assert.Contains("Antes -> Después",Assert.Single(db.Eventos).Descripcion);
    }
    [Fact]
    public async Task EdicionIdenticaNoGeneraEventoNiTransaccion()
    {
        using var db=new Memoria();var m=new Marca { Id=3,Nombre="Igual" };db.Attach(m);
        await Guardar(db,m,"MARCA_MODIFICADA",false);
        Assert.Empty(db.Eventos);Assert.Equal(0,db.Guardados);Assert.Null(db.Fachada.Ultima);
    }
    [Fact]
    public async Task ActorIncompatibleFallaAntesDeGuardar()
    {
        using var db=new Memoria();var m=new Marca { Nombre="Prueba" };db.Add(m);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>Guardar(db,m,"MARCA_CREADA",true,8));
        Assert.Equal(0,db.Guardados);Assert.Null(db.Fachada.Ultima);Assert.Empty(db.Eventos);
    }
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task CambioEstadoRegistraDiferencia(bool activo)
    {
        using var db=new Memoria();var m=new Modelo { Id=3,Nombre="Prueba",MarcaId=1,Activo=activo };db.Attach(m);m.Activo=!activo;
        await Guardar(db,m,activo?"MODELO_DESACTIVADO":"MODELO_ACTIVADO",false);
        Assert.Contains($"Activo: {activo} -> {!activo}",Assert.Single(db.Eventos).Descripcion);
    }
    private sealed class Memoria : MecaniCarContext
    {
        public Fachada Fachada { get; }
        public int Guardados;public int FallarEn;
        public List<Auditoria> Eventos { get; }=new();
        public Memoria():base(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer("Server=invalid;Database=NoConexion;Integrated Security=True").Options) { Fachada=new(this); }
        public override DatabaseFacade Database=>Fachada;
        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken=default)
        {
            Guardados++;if(Guardados==FallarEn)throw new InvalidOperationException("Fallo simulado.");
            foreach(var entry in ChangeTracker.Entries().Where(e=>e.State==EntityState.Added).ToList())
            {
                entry.Property("Id").CurrentValue=100;
                if(entry.Entity is Auditoria a)Eventos.Add(a);
            }
            ChangeTracker.AcceptAllChanges();return Task.FromResult(1);
        }
    }
    private sealed class Fachada(DbContext db):DatabaseFacade(db)
    {
        public Transaccion? Ultima;public Transaccion? Externa;
        public override IDbContextTransaction? CurrentTransaction=>Externa;
        public override Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken ct=default)
        { Ultima=new();return Task.FromResult<IDbContextTransaction>(Ultima); }
    }
    private sealed class Transaccion:IDbContextTransaction
    {
        public bool Confirmada,Liberada;
        public Guid TransactionId { get; }=Guid.NewGuid();
        public void Commit()=>Confirmada=true;
        public Task CommitAsync(CancellationToken ct=default) { Commit();return Task.CompletedTask; }
        public void Rollback() { }
        public Task RollbackAsync(CancellationToken ct=default)=>Task.CompletedTask;
        public void Dispose()=>Liberada=true;
        public ValueTask DisposeAsync() { Dispose();return ValueTask.CompletedTask; }
    }
}
