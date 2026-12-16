using System.Reflection;
using System.Security.Claims;
using System.Text.RegularExpressions;
using MecaniCar360.Controllers;
using MecaniCar360.Data;
using MecaniCar360.Data.Integridad;
using MecaniCar360.Models;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MecaniCar360.Tests;
public class AuditoriaSesionesTests
{
    private static readonly DateTime Fecha = new(2026,12,4,12,0,0,DateTimeKind.Utc);
    private static ClaimsPrincipal Principal(int actor=7, Guid? id=null) {
        var claims=new List<Claim> { new(ClaimTypes.NameIdentifier,actor.ToString()),new(ClaimTypes.Role,"CAJA") };
        if(id.HasValue)claims.Add(new(SesionAuditoria.Claim,id.Value.ToString("N")));
        return new(new ClaimsIdentity(claims,"Prueba"));
    }
    private static T Invocar<T>(string nombre,params object?[] args) =>
        (T)typeof(AuditoriaService).GetMethod(nombre,BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,args)!;
    [Fact]
    public void SesionesSimultaneasTienenIdentidadIndependienteYPerfilInicial() {
        var a=Invocar<SesionAuditoria>("CrearSesion",Principal(),Fecha);
        var b=Invocar<SesionAuditoria>("CrearSesion",Principal(),Fecha);
        Assert.NotEqual(a.Id,b.Id); Assert.Equal(7,a.UsuarioId); Assert.Equal("CAJA",a.RolesInicio);
        Assert.Equal(Fecha,a.InicioUtc); Assert.Null(a.CierreUtc);Assert.Null(a.MotivoCierre);
        Assert.Null(SesionAuditoria.LeerId(new ClaimsPrincipal()));
        Assert.Equal(a.Id,SesionAuditoria.LeerId(Principal(id:a.Id)));
        Assert.IsType<UnauthorizedAccessException>(Assert.Throws<TargetInvocationException>(()=>Invocar<SesionAuditoria>("CrearSesion",new ClaimsPrincipal(),Fecha)).InnerException);
    }
    [Theory]
    [InlineData("")] [InlineData("invalido")] [InlineData("00000000000000000000000000000000")]
    public void CookieNoAdmiteCorrelacionInvalida(string id) {
        var p=Principal();((ClaimsIdentity)p.Identity!).AddClaim(new(SesionAuditoria.Claim,id));
        Assert.Throws<UnauthorizedAccessException>(()=>SesionAuditoria.LeerId(p));
    }
    [Fact]
    public void CookieNoAdmiteDosIdentificadores() {
        var p=Principal(id:Guid.NewGuid());((ClaimsIdentity)p.Identity!).AddClaim(new(SesionAuditoria.Claim,Guid.NewGuid().ToString("N")));
        Assert.Throws<UnauthorizedAccessException>(()=>SesionAuditoria.LeerId(p));
    }
    [Fact]
    public void CierreEsIdempotenteYSoloCierraLaSesionIndicada() {
        var a=Invocar<SesionAuditoria>("CrearSesion",Principal(),Fecha);
        var b=Invocar<SesionAuditoria>("CrearSesion",Principal(),Fecha);
        Assert.True(Invocar<bool>("PrepararCierre",a,Fecha.AddMinutes(1)));
        Assert.False(Invocar<bool>("PrepararCierre",a,Fecha.AddMinutes(2)));
        Assert.Equal(Fecha.AddMinutes(1),a.CierreUtc);Assert.Equal("Voluntario",a.MotivoCierre);Assert.Null(b.CierreUtc);
        Assert.False(Invocar<bool>("PrepararCierre",null,Fecha));
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(()=>Invocar<bool>("PrepararCierre",b,Fecha.AddMinutes(-1))).InnerException);
        Assert.Null(b.CierreUtc);
    }
    [Fact]
    public void RegistroAsociaActorYCookieSinGuardarNiDuplicar() {
        using var db=AuditoriaConsultaTests.Contexto();var id=Guid.NewGuid();
        var service=new AuditoriaService(db,new HttpContextAccessor {HttpContext=new DefaultHttpContext {User=Principal(id:id)}},null!,NullLogger<AuditoriaService>.Instance,new PermisoService(db));
        var m=typeof(AuditoriaService).GetMethod("RegistrarOperacion",BindingFlags.Instance|BindingFlags.NonPublic)!;
        m.Invoke(service,new object?[]{"ORDEN_TOMADA","OrdenTrabajo",42,7,"Operación"});
        var e=Assert.Single(db.ChangeTracker.Entries<Auditoria>()).Entity;
        Assert.Equal(id,e.SesionAuditoriaId);Assert.Equal(7,e.UsuarioId);Assert.Equal("Exito",e.Resultado);Assert.NotNull(e.FechaUtc);
        Assert.Equal(System.Data.ConnectionState.Closed,db.Database.GetDbConnection().State);
        Assert.IsType<UnauthorizedAccessException>(Assert.Throws<TargetInvocationException>(()=>m.Invoke(service,new object?[]{"X","X",1,8,null})).InnerException);
        Assert.Single(db.ChangeTracker.Entries<Auditoria>());
    }
    [Theory]
    [InlineData(7,false,true)] [InlineData(8,false,false)] [InlineData(7,true,false)]
    public void AsociacionRechazaOtroUsuarioOCierre(int actor,bool cerrada,bool esperado) {
        var id=Guid.NewGuid();var e=new Auditoria {SesionAuditoriaId=id,UsuarioId=7};
        var s=new SesionAuditoria {Id=id,UsuarioId=actor,CierreUtc=cerrada?Fecha:null};
        var t=typeof(MecaniCarContext).Assembly.GetType("MecaniCar360.Data.Integridad.ValidacionSesionesAuditoria")!;
        Assert.Equal(esperado,(bool)t.GetMethod("Compatible",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,new object[]{e,s})!);
    }
    [Fact]
    public void FiltrosCombinadosYPaginacionConservanTodosLosValores() {
        var f=new AuditoriaFiltroViewModel {UsuarioId=7,Desde=Fecha.Date,Hasta=Fecha.Date,Modulo="Taller",Accion="ORDEN_TOMADA",Entidad="OrdenTrabajo",EntidadId=42,Resultado="Exito"};
        var good=new Auditoria {Id=1,UsuarioId=7,FechaUtc=Fecha,Accion="ORDEN_TOMADA",Entidad="OrdenTrabajo",EntidadId=42,Resultado="Exito"};
        var bad=new Auditoria {Id=2,UsuarioId=7,FechaUtc=Fecha,Accion="ORDEN_TOMADA",Entidad="OrdenTrabajo",EntidadId=43,Resultado="Exito"};
        Assert.Same(good,Assert.Single(AuditoriaConsultaTests.Filtrar(new[]{good,bad}.AsQueryable(),f)));
        var rutas=f.Rutas(2);Assert.Equal("2",rutas["Pagina"]);Assert.Equal("42",rutas["EntidadId"]);Assert.Equal("Exito",rutas["Resultado"]);
        Assert.Equal("Taller",rutas["Modulo"]);Assert.Equal("ORDEN_TOMADA",rutas["Accion"]);Assert.Equal("7",rutas["UsuarioId"]);
        using var db=AuditoriaConsultaTests.Contexto();
        var sql=AuditoriaConsultaTests.Paginar(AuditoriaConsultaTests.Filtrar(db.Auditorias,f),2).ToQueryString();
        Assert.Contains("OFFSET",sql);Assert.Contains("[Resultado]",sql);Assert.Contains("[EntidadId]",sql);
        Assert.Equal(System.Data.ConnectionState.Closed,db.Database.GetDbConnection().State);
    }
    [Fact]
    public void FiltrosSesionPorOperacionEstadoUsuarioYFechaSonRelacionales() {
        var id=Guid.NewGuid();var s=new SesionAuditoria {Id=id,UsuarioId=7,InicioUtc=Fecha,Eventos=new List<Auditoria>{new(){Accion="ORDEN_TOMADA"}}};
        var f=new SesionAuditoriaFiltro {UsuarioId=7,Desde=Fecha.Date,Hasta=Fecha.Date,Estado="SinCierre",Accion="ORDEN_TOMADA"};
        Assert.Same(s,Assert.Single(Invocar<IQueryable<SesionAuditoria>>("FiltrarSesiones",new[]{s}.AsQueryable(),f)));
        f.Estado="Cerrada";Assert.Empty(Invocar<IQueryable<SesionAuditoria>>("FiltrarSesiones",new[]{s}.AsQueryable(),f));
        using var db=AuditoriaConsultaTests.Contexto();
        var sql=Invocar<IQueryable<SesionAuditoria>>("FiltrarSesiones",db.SesionesAuditoria,f).ToQueryString();
        Assert.Contains("EXISTS",sql);Assert.Contains("[CierreUtc] IS NOT NULL",sql);
        Assert.Equal("ORDEN_TOMADA",f.Rutas(2)["Accion"]);
    }
    [Fact]
    public async Task SesionesYDetalleExigenPermisoSinConsultarInformacion() {
        using var c=new FormulariosMutacionesTests.SoloLecturaVacia();
        using var db=new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(c).Options);
        var service=AuditoriaConsultaTests.Servicio(db);
        Assert.False((await service.SesionesAsync(7,new())).Exitoso);Assert.False((await service.SesionAsync(7,Guid.NewGuid(),1)).Exitoso);
        var controller=new AuditoriaController(service){ControllerContext=new(){HttpContext=new DefaultHttpContext{User=Principal()}}};
        Assert.IsType<ForbidResult>(await controller.Sesiones(new()));Assert.IsType<ForbidResult>(await controller.Sesion(Guid.NewGuid()));
        Assert.Empty(db.ChangeTracker.Entries());
    }
    [Theory]
    [InlineData("Sesiones")] [InlineData("Sesion")]
    public void NuevosEndpointsSonSoloLecturaYProtegidos(string accion) {
        var m=typeof(AuditoriaController).GetMethod(accion)!;
        Assert.NotNull(m.GetCustomAttribute<MecaniCar360.Attributes.PermisoAttribute>());Assert.NotNull(m.GetCustomAttribute<HttpGetAttribute>());
    }
    [Fact]
    public void MetadatosProtegidosYRelacionCompuestaImpidenAtribucionAjena() {
        using var db=AuditoriaConsultaTests.Contexto();
        var a=db.Model.FindEntityType(typeof(Auditoria))!;var s=db.Model.FindEntityType(typeof(SesionAuditoria))!;
        var fk=Assert.Single(a.GetForeignKeys(),f=>f.PrincipalEntityType==s);
        Assert.Equal(new[]{"SesionAuditoriaId","UsuarioId"},fk.Properties.Select(p=>p.Name));Assert.Equal(DeleteBehavior.Restrict,fk.DeleteBehavior);
        var def=Assert.Single(RegistroEntidadesProtegidas.Todas,e=>e.Tipo==typeof(Auditoria));
        Assert.Contains("SesionAuditoriaId",def.Campos);Assert.Contains("FechaUtc",def.Campos);Assert.Contains("Resultado",def.Campos);
        Assert.Equal(new[]{"Id","UsuarioId","RolesInicio","InicioUtc","CierreUtc","MotivoCierre"},Assert.Single(RegistroEntidadesProtegidas.Todas,e=>e.Tipo==typeof(SesionAuditoria)).Campos);
        Assert.DoesNotContain("FechaUtc",Assert.Single(RegistroEntidadesProtegidas.TransicionAuditoria.DefinicionPrevia).Campos);
    }
    [Fact]
    public void MigracionEsAditivaYDownRechazaPerdidaDeDatosOIntegridad() {
        using var db=AuditoriaConsultaTests.Contexto();var assembly=db.GetService<IMigrationsAssembly>();
        var type=assembly.Migrations.Single(x=>x.Key.EndsWith("AuditoriaPorSesionYOperacion",StringComparison.Ordinal)).Value;
        var migration=assembly.CreateMigration(type,db.Database.ProviderName!);
        Assert.All(migration.UpOperations,o=>Assert.True(o is AddColumnOperation or CreateTableOperation or CreateIndexOperation or AddCheckConstraintOperation or AddForeignKeyOperation));
        Assert.All(migration.UpOperations.OfType<AddColumnOperation>(),o=>{Assert.Equal("Auditorias",o.Table);Assert.True(o.IsNullable);});
        var guard=Assert.IsType<SqlOperation>(migration.DownOperations[0]);Assert.Contains("THROW 51000",guard.Sql);Assert.Contains("DigitosVerificadoresVerticales",guard.Sql);
    }
    [Fact]
    public void HistoricoSinSesionNiResultadoNoSeInventa() {
        var fecha=new DateTime(2020,1,1,10,0,0);var dto=new AuditoriaConsultaViewModel {Fecha=fecha,Accion="DESCONOCIDO"};
        Assert.Equal(fecha,dto.FechaPresentacion);Assert.Null(dto.FechaUtc);Assert.Null(dto.SesionAuditoriaId);Assert.Null(dto.Resultado);Assert.Equal("Otros",dto.Modulo);
    }
    [Fact]
    public void ResumenEconomicoConservaImportesSinSerializarFactura() {
        var factura=new Factura {Id=42,Subtotal=100m,DescuentoValor=10m,MontoDescuento=10m,Total=90m,Observaciones="PRIVADO"};
        var texto=(string)typeof(FacturaService).GetMethod("ResumenEconomico",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,new object[]{factura})!;
        factura.Total=200m;Assert.Contains("100.00",texto);Assert.Contains("90.00",texto);Assert.DoesNotContain("PRIVADO",texto);Assert.DoesNotContain("200.00",texto);
    }
    [Fact]
    public void IdentificadoresGuidYMetadatosAlteradosCambianDvhSinCambiarTokensAnteriores() {
        var id=Guid.ParseExact("00112233445566778899aabbccddeeff","N");
        Assert.Equal("V32:00112233445566778899aabbccddeeff;",SerializadorCanonico.Token(id));
        Assert.Equal("N;",SerializadorCanonico.Token(null));Assert.Equal("V4:1.20;",SerializadorCanonico.Token(1.2m));
        var valores=new object?[]{id,7,"CAJA",Fecha,null,null};
        var original=SerializadorCanonico.Dvh("SesionesAuditoria",valores);
        foreach(var indice in Enumerable.Range(0,6)) {
            var cambio=(object?[])valores.Clone();cambio[indice]=indice switch {0=>Guid.NewGuid(),1=>8,2=>"ADMIN",3=>Fecha.AddSeconds(1),4=>Fecha.AddMinutes(1),_=>"Voluntario"};
            Assert.NotEqual(original,SerializadorCanonico.Dvh("SesionesAuditoria",cambio));
        }
        Assert.NotEqual(SerializadorCanonico.Dvh("Auditorias",new object?[]{null,null,null}),
            SerializadorCanonico.Dvh("Auditorias",new object?[]{Fecha,"Exito",id}));
    }
    [Theory]
    [InlineData(false,false)] [InlineData(false,true)] [InlineData(true,false)] [InlineData(true,true)]
    public async Task TransicionRechazaSinConfirmacionesOContextoLimpioAntesDeSql(bool confirma,bool ventana) {
        using var db=AuditoriaConsultaTests.Contexto();
        if(confirma && ventana) db.Auditorias.Add(new Auditoria {Accion="PENDIENTE"});
        await Assert.ThrowsAsync<InvalidOperationException>(()=>new IntegridadService(db).TransicionarAuditoriaAsync("",confirma,ventana));
        Assert.Equal(System.Data.ConnectionState.Closed,db.Database.GetDbConnection().State);
    }
    [Fact]
    public void CodigosUnicosYDashboardSinEventos() {
        Assert.Equal(CatalogoAuditoria.Operaciones.Count,CatalogoAuditoria.Operaciones.Select(o=>o.Codigo).Distinct().Count());
        Assert.NotEqual(CatalogoAuditoria.Describir("ORDEN_TOMADA").Etiqueta,CatalogoAuditoria.Describir("MECANICO_ASIGNADO").Etiqueta);
        Assert.Null(typeof(DashboardViewModel).GetProperty("Actividad"));
    }
    [Theory]
    [InlineData("CUENTA_BLOQUEADA")]
    [InlineData("CUENTA_DESBLOQUEADA")]
    [InlineData("CLIENTE_EMAIL_SOLICITADO")]
    [InlineData("CLIENTE_EMAIL_CONFIRMADO")]
    [InlineData("CLIENTE_EMAIL_RECHAZADO")]
    public void EventosDeCuentaYCorreoSeFiltranPorSeguridadYOperacion(string codigo)
    {
        var datos = new[] { new Auditoria { Accion = codigo }, new Auditoria { Accion = "MARCA_CREADA" } }.AsQueryable();
        var filas = AuditoriaConsultaTests.Filtrar(datos, new() { Modulo = "Seguridad", Accion = codigo });
        Assert.Equal(codigo, Assert.Single(filas).Accion);
        Assert.NotEqual(codigo, CatalogoAuditoria.Describir(codigo).Etiqueta);
    }

    [Fact]
    public void CodigosDeAuditoriaEmitidosEstanEnElCatalogo() {
        var root=new DirectoryInfo(AppContext.BaseDirectory);
        while(root is not null && !File.Exists(Path.Combine(root.FullName,"MecaniCar360.csproj"))) root=root.Parent;
        var projectRoot=root?.FullName ?? throw new InvalidOperationException("No se encontró la raíz del proyecto.");
        var files=new[]{"Services","Controllers","Data"}
            .SelectMany(directory=>Directory.GetFiles(Path.Combine(projectRoot,directory),"*.cs",SearchOption.AllDirectories));
        var patterns=new[]{
            @"RegistrarOperacion\s*\(\s*""([A-Z][A-Z0-9_]*)""",
            @"RegistrarOnboarding\s*\(\s*""([A-Z][A-Z0-9_]*)""",
            @"RegistrarSesionAsync\s*\(\s*""([A-Z][A-Z0-9_]*)""",
            @"Registrar(?:BootstrapAdmin|EventoCuenta|EmailCliente)\s*\([^,]+,\s*""([A-Z][A-Z0-9_]*)""",
            @"Auditoria\s*\{[^}]*?\bAccion\s*=\s*""([A-Z][A-Z0-9_]*)"""
        };
        var emitted=new HashSet<string>(StringComparer.Ordinal);
        foreach(var file in files) {
            var source=File.ReadAllText(file);
            foreach(var pattern in patterns)
                foreach(Match match in Regex.Matches(source,pattern,RegexOptions.Singleline))
                    emitted.Add(match.Groups[1].Value);
            if(Path.GetFileName(file).StartsWith("AuditoriaService",StringComparison.Ordinal)) {
                foreach(Match match in Regex.Matches(source,@"Crear\s*\(\s*""([A-Z][A-Z0-9_]*)"""))
                    emitted.Add(match.Groups[1].Value);
                foreach(Match match in Regex.Matches(source,@"\?\s*""([A-Z][A-Z0-9_]*)""\s*:\s*""([A-Z][A-Z0-9_]*)"""))
                { emitted.Add(match.Groups[1].Value); emitted.Add(match.Groups[2].Value); }
            }
            // Primer argumento completo de cada emisión (con anidamiento de paréntesis, ternarios y cadenas):
            // todo literal con forma de código que contenga se considera emitido.
            foreach (Match call in Regex.Matches(source, @"Registrar(?:Operacion|Onboarding|SesionAsync)\s*\("))
                foreach (Match literal in Regex.Matches(PrimerArgumento(source, call.Index + call.Length), @"""([A-Z][A-Z0-9_]*)"""))
                    emitted.Add(literal.Groups[1].Value);
        }
        var catalog=CatalogoAuditoria.Operaciones.Select(o=>o.Codigo).ToHashSet(StringComparer.Ordinal);
        var missing=emitted.Where(code=>!catalog.Contains(code)).OrderBy(code=>code,StringComparer.Ordinal).ToArray();
        Assert.NotEmpty(emitted);
        // Retirados los cuatro emisores OAuth; las etiquetas históricas permanecen.
        Assert.Equal(116,emitted.Count);   // Incluye dos eventos de bloqueo y tres de cambio de correo.
        Assert.DoesNotContain(emitted, code => code.Contains("GOOGLE", StringComparison.Ordinal));
        Assert.Empty(missing);
    }

    private static string PrimerArgumento(string source, int inicio)
    {
        int profundidad = 0;
        for (int i = inicio; i < source.Length; i++)
        {
            char c = source[i];
            if (c == '"') { i++; while (i < source.Length && source[i] != '"') { if (source[i] == '\\') i++; i++; } continue; }
            if (c == '(' || c == '[' || c == '{') profundidad++;
            else if (c == ')' || c == ']' || c == '}') { if (profundidad == 0) return source[inicio..i]; profundidad--; }
            else if (c == ',' && profundidad == 0) return source[inicio..i];
        }
        return source[inicio..];
    }
}
