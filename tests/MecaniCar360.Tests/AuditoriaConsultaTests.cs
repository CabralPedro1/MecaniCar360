using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Security.Claims;
using MecaniCar360.Attributes;
using MecaniCar360.Controllers;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MecaniCar360.Tests;
public class AuditoriaConsultaTests
{
    internal static IQueryable<Auditoria> Filtrar(IQueryable<Auditoria> q, AuditoriaFiltroViewModel f) =>
        (IQueryable<Auditoria>)typeof(AuditoriaService).GetMethod("Filtrar", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object[] { q, f })!;
    internal static IQueryable<Auditoria> Paginar(IQueryable<Auditoria> q, int p) =>
        (IQueryable<Auditoria>)typeof(AuditoriaService).GetMethod("Paginar", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object[] { q, p })!;
    internal static AuditoriaService Servicio(MecaniCarContext db, int actor = 7) => new(db,
        new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, actor.ToString()) }, "prueba")) } },
        null!, NullLogger<AuditoriaService>.Instance, new PermisoService(db));
    internal static MecaniCarContext Contexto() => new(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer("Server=invalid;Database=NoConexion;Integrated Security=True").Options);
    [Fact]
    public void RangoIncluyeDiaFinal_FiltraUsuarioYOperacionExactos()
    {
        var dia = new DateTime(2026, 11, 24);
        var datos = new[] {
            new Auditoria { Id=1, Fecha=dia.AddTicks(-1), UsuarioId=7, Accion="MARCA_CREADA" },
            new Auditoria { Id=2, Fecha=dia, UsuarioId=7, Accion="MARCA_CREADA" },
            new Auditoria { Id=3, Fecha=dia.AddDays(1).AddTicks(-1), UsuarioId=7, Accion="MARCA_CREADA" },
            new Auditoria { Id=4, Fecha=dia.AddDays(1), UsuarioId=7, Accion="MARCA_CREADA" },
            new Auditoria { Id=5, Fecha=dia, UsuarioId=8, Accion="MARCA_CREADA" },
            new Auditoria { Id=6, Fecha=dia, UsuarioId=7, Accion="MARCA_MODIFICADA" },
            new Auditoria { Id=7, Fecha=dia, UsuarioId=null, Accion="MARCA_CREADA" }
        }.AsQueryable();
        Assert.Equal(new[] { 2, 3 }, Filtrar(datos, new() { Desde=dia, Hasta=dia, UsuarioId=7, Accion=" MARCA_CREADA " }).Select(a=>a.Id));
        Assert.Equal(7, Filtrar(datos,new()).Count());
    }
    [Fact]
    public void PaginacionEstableSinDuplicadosYTraduccionRelacional()
    {
        var datos=Enumerable.Range(1,60).Select(i=>new Auditoria { Id=i, Fecha=new DateTime(2026,1,1) }).AsQueryable();
        Assert.Equal(Enumerable.Range(36,25).Reverse(),Paginar(datos,1).Select(a=>a.Id));
        Assert.Equal(Enumerable.Range(11,25).Reverse(),Paginar(datos,2).Select(a=>a.Id));
        Assert.Equal(10,Paginar(datos,3).Count());
        using var db=Contexto();
        var sql=Paginar(Filtrar(db.Auditorias,new() { Desde=new DateTime(2026,1,1),Hasta=new DateTime(2026,1,2),UsuarioId=7,Accion="X" }),2).ToQueryString();
        Assert.Contains("ORDER BY",sql); Assert.Contains("OFFSET",sql); Assert.Contains("FETCH NEXT",sql);
        Assert.Contains("[UsuarioId]",sql); Assert.Contains("[Accion]",sql);
        Assert.Equal(System.Data.ConnectionState.Closed,db.Database.GetDbConnection().State);
    }
    [Theory]
    [InlineData(0)] [InlineData(-1)] [InlineData(1)]
    public void ValidacionFiltro(int usuario)
    {
        var f=new AuditoriaFiltroViewModel { UsuarioId=usuario };
        Assert.Equal(usuario>0,Validator.TryValidateObject(f,new ValidationContext(f),new List<ValidationResult>(),true));
        f.UsuarioId=7;f.Desde=new DateTime(2026,2,1);f.Hasta=new DateTime(2026,1,1);
        Assert.False(Validator.TryValidateObject(f,new ValidationContext(f),new List<ValidationResult>(),true));
    }
    [Fact]
    public async Task ConsultaYDetalleRechazanActorSinPermiso()
    {
        using var c=new FormulariosMutacionesTests.SoloLecturaVacia();
        using var db=new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(c).Options);
        var servicio=Servicio(db);
        Assert.False((await servicio.ConsultarAsync(7,new())).Exitoso);
        Assert.False((await servicio.DetalleAsync(7,42)).Exitoso);
        var controller=new AuditoriaController(servicio) { ControllerContext=new ControllerContext { HttpContext=new DefaultHttpContext { User=new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier,"7") },"prueba")) } } };
        Assert.IsType<ForbidResult>(await controller.Index(new()));
        Assert.IsType<ForbidResult>(await controller.Detalle(42));
        Assert.Empty(db.ChangeTracker.Entries());
    }
    [Theory]
    [InlineData("Index")] [InlineData("Detalle")]
    public void TodasLasConsultasExigenPatenteYNoExponenMutaciones(string accion)
    {
        var m=typeof(AuditoriaController).GetMethod(accion)!;
        Assert.NotNull(m.GetCustomAttribute<PermisoAttribute>());
        Assert.NotNull(m.GetCustomAttribute<HttpGetAttribute>());
        Assert.DoesNotContain(typeof(AuditoriaController).GetMethods(), x=>x.GetCustomAttribute<HttpPostAttribute>()!=null);
    }
    [Fact]
    public void DetalleProyectaSoloCamposExistentesYConservaActorNulo()
    {
        var fecha=new DateTime(2026,11,24,10,30,0);
        var datos=new[] { new Auditoria { Id=42,Fecha=fecha,Accion="CLIENTE_AUSENTE_AUTOMATICO",Entidad="Turno",EntidadId=9,Descripcion="Sistema" } }.AsQueryable();
        var q=(IQueryable<AuditoriaConsultaViewModel>)typeof(AuditoriaService).GetMethod("Proyectar",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,new object[]{datos})!;
        var r=Assert.Single(q);Assert.Equal(42,r.Id);Assert.Equal(fecha,r.Fecha);Assert.Null(r.Actor);Assert.Null(r.UsuarioId);
        Assert.Equal("Turno",r.Entidad);Assert.Equal(9,r.EntidadId);Assert.Equal("Sistema",r.Descripcion);
    }
    [Fact]
    public void DiferenciasPermitidas_NoSerializanIdentificadoresNiTextoLibre()
    {
        using var db=Contexto();var v=new Vehiculo { Id=5,Patente="ANTERIOR",Vin="VIN-ANTERIOR",Anio=2020 };
        db.Attach(v);v.Patente="NUEVA";v.Vin="VIN-NUEVO";v.ModeloManual="TEXTO-PRIVADO";v.Anio=2021;
        var texto=(string)typeof(AuditoriaService).GetMethod("DescribirCambios",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(Servicio(db),new object[]{v})!;
        Assert.Contains("Anio: 2020 -> 2021",texto);Assert.Contains("Patente: modificado",texto);
        Assert.DoesNotContain("ANTERIOR",texto);Assert.DoesNotContain("VIN-NUEVO",texto);Assert.DoesNotContain("TEXTO-PRIVADO",texto);
    }
}
