using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Security.Claims;
using MecaniCar360.Attributes;
using MecaniCar360.Controllers;
using MecaniCar360.Data;
using MecaniCar360.Data.Integridad;
using MecaniCar360.Helpers;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MecaniCar360.Tests;
public class CatalogosExcepcionesTests
{
    [Theory]
    [InlineData(1, 2, null, null, true)]
    [InlineData(1, null, null, "Modelo excepcional", true)]
    [InlineData(null, null, "Marca excepcional", "Modelo excepcional", true)]
    [InlineData(null, 2, "Marca", null, false)]
    [InlineData(1, 2, "Marca", null, false)]
    [InlineData(1, 2, null, "Modelo", false)]
    [InlineData(null, null, null, null, false)]
    [InlineData(1, null, null, " ", false)]
    [InlineData(null, null, " ", "Modelo", false)]
    [InlineData(0, 2, null, null, false)]
    [InlineData(1, 0, null, null, false)]
    public void CombinacionesVehiculo_ValidacionReal(int? marca, int? modelo, string? manualMarca, string? manualModelo, bool valido)
    {
        var v = new Vehiculo { Patente = "TEST123", Anio = 2026, MarcaId = marca, ModeloId = modelo, MarcaManual = manualMarca, ModeloManual = manualModelo };
        var errores = new List<ValidationResult>();
        Assert.Equal(valido, Validator.TryValidateObject(v, new ValidationContext(v), errores, true));
        Assert.Equal(valido, ReferenciaVehiculo.EsValida(marca, modelo, manualMarca, manualModelo));
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task ValidacionServicioManual_NoAgregaCatalogos(bool marcaCatalogo)
    {
        using var conexion = new FormulariosMutacionesTests.SoloLecturaVacia();
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(conexion).Options);
        var servicio = new VehiculoService(db, new PermisoService(db), null!);
        var v = new Vehiculo { Patente = "TEST123", Anio = 2026, MarcaId = marcaCatalogo ? 99 : null, MarcaManual = marcaCatalogo ? null : "  Otra  ", ModeloManual = "  Manual  " };
        var resultado = await (Task<ServiceResult>)typeof(VehiculoService).GetMethod("ValidarVehiculoAsync", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(servicio, new object?[] { v, null })!;
        Assert.Equal(!marcaCatalogo, resultado.Exitoso); // No existe la marca 99 en el transporte vacío.
        if (!marcaCatalogo) { Assert.Equal("Otra", v.MarcaManual); Assert.Equal("Manual", v.ModeloManual); }
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Theory]
    [InlineData(null, 0)] [InlineData(2, 1)] [InlineData(3, 0)]
    public void CompatibilidadExacta_NoInterpretaTextoNiIncluyeInactivos(int? modelo, int cantidad)
    {
        var repuestos = new[] { new Repuesto { Id = 1, SKU = "A", Nombre = "Uno" },
            new Repuesto { Id = 2, SKU = "B", Nombre = "Dos", Activo = false },
            new Repuesto { Id = 3, SKU = "C", Nombre = "Tres", Compatibilidad = "Modelo 2" } }.AsQueryable();
        var relaciones = new[] { new RepuestoModeloCompatible { RepuestoId = 1, ModeloId = 2 }, new RepuestoModeloCompatible { RepuestoId = 2, ModeloId = 2 } }.AsQueryable();
        Assert.Equal(cantidad, Filtrar(repuestos, relaciones, modelo).Count());
    }
    private static IQueryable<Repuesto> Filtrar(IQueryable<Repuesto> r, IQueryable<RepuestoModeloCompatible> c, int? m) =>
        (IQueryable<Repuesto>)typeof(StockService).GetMethod("Compatibles", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object?[] { r, c, m })!;

    [Fact]
    public void Modelo_ClavesRestriccionesYExclusionExplicita()
    {
        using var db = Contexto();
        var entidad = db.Model.FindEntityType(typeof(RepuestoModeloCompatible))!;
        Assert.Equal(new[] { "RepuestoId", "ModeloId" }, entidad.FindPrimaryKey()!.Properties.Select(p => p.Name));
        Assert.Equal(2, entidad.GetForeignKeys().Count());
        Assert.All(entidad.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));
        Assert.Null(entidad.FindProperty("DVH"));
        Assert.DoesNotContain(RegistroEntidadesProtegidas.Todas, e => e.Tipo == typeof(RepuestoModeloCompatible));
        Assert.Equal(14, RegistroEntidadesProtegidas.Todas.Count);
        Assert.Equal("Id,SKU,Nombre,Marca,Modelo,Compatibilidad,CategoriaId,PrecioVenta,StockActual,StockMinimo,Activo,FechaCreacion", string.Join(",", RegistroEntidadesProtegidas.Todas.Single(e => e.Tipo == typeof(Repuesto)).Campos));
        var sql = Filtrar(db.Repuestos, db.RepuestoModelosCompatibles, 2).ToQueryString();
        Assert.Contains("EXISTS", sql); Assert.Contains("ModeloId", sql);
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Fact]
    public void DiferenciasModelo_SoloCambiosAutorizadosAntesDeGenerarMigracion()
    {
        using var db = Contexto();
        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot!.Model;
        snapshot = db.GetService<IModelRuntimeInitializer>().Initialize(snapshot);
        var actual = db.GetService<IDesignTimeModel>().Model;
        var cambios = db.GetService<IMigrationsModelDiffer>().GetDifferences(snapshot.GetRelationalModel(), actual.GetRelationalModel());
        foreach (var op in cambios)
        {
            Assert.True(op switch {
                AlterColumnOperation a => a.Table == "Vehiculos" && new[] { "MarcaId", "ModeloId" }.Contains(a.Name) && a.IsNullable,
                AddColumnOperation a => a.Table == "Vehiculos" && new[] { "MarcaManual", "ModeloManual" }.Contains(a.Name),
                AddCheckConstraintOperation a => a.Table == "Vehiculos" && a.Name == "CK_Vehiculos_ReferenciaCatalogoManual",
                CreateTableOperation a => a.Name == "RepuestoModeloCompatible",
                CreateIndexOperation a => a.Table == "RepuestoModeloCompatible",
                _ => false }, op.GetType().Name);
        }
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void Compatibilidad_AuditoriaYRelacionEnMismoContexto(bool agregar)
    {
        using var db = Contexto();
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "7") }, "prueba")) };
        var auditoria = new AuditoriaService(db, new HttpContextAccessor { HttpContext = http }, null!, NullLogger<AuditoriaService>.Instance, new PermisoService(db));
        var stock = new StockService(db, new PermisoService(db), auditoria, null!);
        var relacion = new RepuestoModeloCompatible { RepuestoId = 10, ModeloId = 20 };
        if (!agregar) db.Attach(relacion);
        typeof(StockService).GetMethod("RegistrarCambioCompatibilidad", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(stock, new object[] { relacion, agregar, 7 });
        Assert.Equal(agregar ? EntityState.Added : EntityState.Deleted, db.Entry(relacion).State);
        var registro = Assert.Single(db.ChangeTracker.Entries<Auditoria>()).Entity;
        Assert.Equal(agregar ? "COMPATIBILIDAD_REPUESTO_AGREGADA" : "COMPATIBILIDAD_REPUESTO_RETIRADA", registro.Accion);
        Assert.Equal(7, registro.UsuarioId); Assert.Equal(10, registro.EntidadId); Assert.Equal("Modelo #20.", registro.Descripcion);
        Assert.Empty(db.ChangeTracker.Entries<Repuesto>());
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Fact]
    public void Auditoria_ActorDistintoImpideRegistrarRelacion()
    {
        using var db = Contexto();
        var auditoria = new AuditoriaService(db, new HttpContextAccessor(), null!, NullLogger<AuditoriaService>.Instance, new PermisoService(db));
        var stock = new StockService(db, new PermisoService(db), auditoria, null!);
        var error = Assert.Throws<TargetInvocationException>(() => typeof(StockService).GetMethod("RegistrarCambioCompatibilidad", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(stock, new object[] { new RepuestoModeloCompatible { RepuestoId = 1, ModeloId = 2 }, true, 7 }));
        Assert.IsType<UnauthorizedAccessException>(error.InnerException); Assert.Empty(db.ChangeTracker.Entries());
    }

    [Theory]
    [InlineData(typeof(MarcaController))] [InlineData(typeof(ModeloController))] [InlineData(typeof(StockController))]
    public void Catalogos_ProtegenGetPostSinRestringirConsulta(Type controller)
    {
        foreach (var metodo in controller.GetMethods().Where(m => new[] { "Crear", "Editar", "CambiarEstado", "Compatibilidades", "CambiarCompatibilidad" }.Contains(m.Name)))
            Assert.NotNull(metodo.GetCustomAttribute<AdminEfectivoAttribute>());
        Assert.Null(controller.GetMethod("Index")!.GetCustomAttribute<AdminEfectivoAttribute>());
        if (controller == typeof(StockController)) {
            Assert.Null(controller.GetMethod("AdministrarProveedores")!.GetCustomAttribute<AdminEfectivoAttribute>());
            Assert.Null(controller.GetMethod("Ingreso")?.GetCustomAttribute<AdminEfectivoAttribute>());
        }
    }

    [Theory]
    [InlineData("ADMIN", true)] [InlineData("CAJA", false)] [InlineData("STOCK", false)] [InlineData("MECANICO", false)] [InlineData("CLIENTE", false)]
    public async Task AdminEfectivo_NoDependeSoloDeLaPatente(string rol, bool permitido)
    {
        var cuenta = new Usuario { Username = "operador-prueba", EmailLogin = "operador@example.invalid", Persona = new Persona { Roles = new() { new PersonaRol { Rol = new Rol { Nombre = rol, Activo = true } } } } };
        var esAdmin = (bool)typeof(PermisoService).GetMethod("EsAdministrador", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object[] { cuenta })!;
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "7") }, "prueba")) };
        var contexto = new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>());
        await (Task)typeof(AdminEfectivoAttribute).GetMethod("VerificarAsync", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, new object[] { contexto, new Func<int, Task<bool>>(_ => Task.FromResult(esAdmin)) })!;
        Assert.Equal(permitido, contexto.Result == null);
        if (!permitido) Assert.IsType<ForbidResult>(contexto.Result);
    }

    [Fact]
    public async Task Servicios_ActorInexistenteNoAbreTransaccionesNiEscribe()
    {
        using var conexion = new FormulariosMutacionesTests.SoloLecturaVacia();
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>().UseSqlServer(conexion).Options);
        var p = new PermisoService(db); var stock = new StockService(db, p, null!, null!);
        var r = new Repuesto { SKU = "TEST", Nombre = "Prueba" };
        var resultados = new[] { await new MarcaService(db, p, null!).CrearAsync(new Marca { Nombre = "Prueba" }, 0),
            await new ModeloService(db, p, null!).CrearAsync(new Modelo { Nombre = "Prueba" }, 0),
            await stock.CrearRepuestoAsync(r, 0), await stock.EditarRepuestoAsync(r, 0), await stock.CambiarEstadoAsync(1, 0),
            await stock.CambiarCompatibilidadAsync(1, 2, true, 0) };
        Assert.All(resultados, r => Assert.False(r.Exitoso)); Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public void PresupuestoMixto_ImportesPropiosSinAlterarStock()
    {
        var repuesto = new Repuesto { Id = 1, SKU = "TEST", Nombre = "Catálogo", PrecioVenta = 90, StockActual = 8 };
        var p = new Presupuesto { Items = new() {
            new PresupuestoItem { Descripcion = "Mano de obra", Cantidad = 2, PrecioUnitario = 20 },
            new PresupuestoItem { Descripcion = "Descripción acordada", Cantidad = 1, PrecioUnitario = 35, RepuestoId = 1, Repuesto = repuesto } } };
        Assert.Equal(75, p.CalcularTotal()); Assert.Equal(8, repuesto.StockActual);
        repuesto.Nombre = "Otra descripción"; repuesto.PrecioVenta = 200;
        Assert.Equal(75, p.CalcularTotal()); Assert.Equal("Descripción acordada", p.Items[1].Descripcion);
        var f = CalificacionEntregaTests.Fuente;
        Assert.Contains("version.Items.Where(i => i.RepuestoId.HasValue)", f("Services/StockService.Lotes.cs"));
        Assert.Contains("factura.Items = version.Items.Select", f("Services/FacturaService.cs"));
        Assert.DoesNotContain("RepuestoModelosCompatibles", f("Services/FacturaService.cs"));
        Assert.DoesNotContain("RepuestoModelosCompatibles", f("Services/PresupuestoService.cs"));
    }

    [Fact]
    public void Migracion_NoModificaDatosExistentesYProtegeReversion()
    {
        using var db = Contexto();
        var assembly = db.GetService<IMigrationsAssembly>();
        var tipo = assembly.Migrations.Single(m => m.Key.EndsWith("_ExcepcionesVehiculoCompatibilidadRepuestos")).Value;
        var migracion = assembly.CreateMigration(tipo, db.Database.ProviderName!);
        Assert.DoesNotContain(migracion.UpOperations, o => o is DropColumnOperation or DropTableOperation or DeleteDataOperation or UpdateDataOperation or InsertDataOperation or SqlOperation);
        Assert.Equal(2, migracion.UpOperations.OfType<AlterColumnOperation>().Count());
        Assert.All(migracion.UpOperations.OfType<AlterColumnOperation>(), o => { Assert.Equal("Vehiculos", o.Table); Assert.True(o.IsNullable); });
        var tabla = Assert.Single(migracion.UpOperations.OfType<CreateTableOperation>());
        Assert.Equal("RepuestoModeloCompatible", tabla.Name); Assert.Equal(2, tabla.ForeignKeys.Count);
        Assert.Equal(new[] { "RepuestoId", "ModeloId" }, tabla.PrimaryKey!.Columns);
        var guardia = Assert.IsType<SqlOperation>(migracion.DownOperations.First());
        Assert.Contains("THROW", guardia.Sql); Assert.Contains("RepuestoModeloCompatible", guardia.Sql); Assert.Contains("MarcaManual", guardia.Sql);
    }

    [Fact]
    public void Compatibilidad_EnTransaccionConAuditoriaSinCambiarConsumidores()
    {
        var fuente = CalificacionEntregaTests.Fuente("Services/StockService.Compatibilidades.cs");
        Assert.Contains("return await EjecutarStockAsync", fuente);
        Assert.Contains("RegistrarCambioCompatibilidad(actual", fuente);
        Assert.Contains("_auditoria.RegistrarOperacion", fuente);
        var wrapper = CalificacionEntregaTests.Fuente("Services/StockService.Lotes.cs");
        var inicio = wrapper.IndexOf("private async Task<ServiceResult> EjecutarStockAsync");
        var bloque = wrapper[inicio..wrapper.IndexOf("private static bool ConflictoStock", inicio)];
        Assert.Contains("IsolationLevel.Serializable", bloque);
        Assert.True(bloque.IndexOf("await _context.SaveChangesAsync()") < bloque.IndexOf("await tx.CommitAsync()"));
        Assert.Contains("await tx.RollbackAsync()", bloque);
        Assert.Contains("ChangeTracker.Clear()", bloque);
    }

    private static MecaniCarContext Contexto() => new(new DbContextOptionsBuilder<MecaniCarContext>()
        .UseSqlServer("Server=127.0.0.1,1;Database=SoloMetadatos;Integrated Security=true;Connect Timeout=1").Options);
}
