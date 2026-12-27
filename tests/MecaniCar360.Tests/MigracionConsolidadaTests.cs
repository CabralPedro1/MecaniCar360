using MecaniCar360.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace MecaniCar360.Tests;

// Reglas de esquema que antes se verificaban inspeccionando migraciones históricas puntuales.
// Ahora se verifican sobre la migración inicial consolidada (el esquema definitivo de una instalación nueva).
public class MigracionConsolidadaTests
{
    private static IReadOnlyList<MigrationOperation> Up => new MecaniCar360.Migrations.InitialCreate().UpOperations;
    private static CreateTableOperation Tabla(string nombre) => Up.OfType<CreateTableOperation>().Single(t => t.Name == nombre);
    private static AddColumnOperation Col(CreateTableOperation t, string nombre) => t.Columns.Single(c => c.Name == nombre);

    [Fact]
    public void Ensamblado_ContieneLaInicialYLasIncrementales_ConSuIdentificador()
    {
        var tipos = typeof(MecaniCarContext).Assembly.GetTypes()
            .Where(t => typeof(Migration).IsAssignableFrom(t) && !t.IsAbstract).ToList();
        var ids = tipos.Select(t => Assert.Single(t.GetCustomAttributes(typeof(MigrationAttribute), false).Cast<MigrationAttribute>()).Id)
            .OrderBy(id => id, StringComparer.Ordinal);
        // Toda migración posterior a la consolidada es incremental y debe declararse aquí.
        Assert.Equal(new[] { "20261217012633_InitialCreate", "20261226003000_CatalogoServicios", "20261226010000_AceptacionYAnticipacion",
            "20261227200000_AnulacionesYGarantiaAplicada", "20261227210000_RecordatoriosAlCliente",
            "20261227220000_CierresDeCaja" }, ids);
    }

    [Fact]
    public void Up_NoContieneTransformacionesHistoricasNiSqlCrudo()
    {
        Assert.DoesNotContain(Up, o => o is SqlOperation or UpdateDataOperation or DeleteDataOperation);
        // Único dato inicial de migración: configuración de recepción (el catálogo de seguridad lo siembra InicializadorBD).
        Assert.Single(Up.OfType<InsertDataOperation>());
    }

    [Fact]
    public void Down_RechazaRevertirConLineasBaseDvvOCuentas()
    {
        var down = new MecaniCar360.Migrations.InitialCreate().DownOperations;
        var guarda = Assert.IsType<SqlOperation>(down[0]);
        Assert.Contains("THROW 51001", guarda.Sql); Assert.Contains("DigitosVerificadoresVerticales", guarda.Sql);
        Assert.Contains("THROW 51002", guarda.Sql); Assert.Contains("[Usuarios]", guarda.Sql);
        Assert.All(down.Skip(1), o => Assert.IsType<DropTableOperation>(o));
    }

    [Fact]
    public void CuposRecepcion_TablaConValorInicial24Y30_ConUnicaFila()
    {
        var t = Tabla("ConfiguracionRecepcion");
        Assert.Contains(t.CheckConstraints, c => c.Name == "CK_ConfiguracionRecepcion_Unica");
        var op = Assert.Single(Up.OfType<InsertDataOperation>());
        Assert.Equal("ConfiguracionRecepcion", op.Table);
        Assert.Equal(24, op.Values[0, Array.IndexOf(op.Columns, "CupoDiario")]);
        Assert.Equal(30, op.Values[0, Array.IndexOf(op.Columns, "ToleranciaMinutos")]);
        Assert.Equal("Recepcionado", MecaniCar360.Helpers.PresentacionTurno.Estado(MecaniCar360.Models.Enums.EstadoTurno.Finalizado));
    }

    [Fact]
    public void StockIdempotencia_TablaTecnicaConDosFkSinCascadaYDosIndices()
    {
        var t = Tabla("OperacionesStockIdempotentes");
        Assert.Equal(2, t.ForeignKeys.Count);
        Assert.All(t.ForeignKeys, fk => Assert.Equal(ReferentialAction.NoAction, fk.OnDelete));
        Assert.Equal(2, Up.OfType<CreateIndexOperation>().Count(i => i.Table == t.Name));
    }

    [Fact]
    public void InvitacionCliente_EmisorOpcional_ConFkRestrict()
    {
        var t = Tabla("InvitacionesCliente");
        Assert.True(Col(t, "EmitidaPorUsuarioId").IsNullable);
        var fk = Assert.Single(t.ForeignKeys, f => f.Columns.Contains("EmitidaPorUsuarioId"));
        Assert.Equal("Usuarios", fk.PrincipalTable);
        Assert.Equal(ReferentialAction.Restrict, fk.OnDelete);
    }

    [Fact]
    public void DniPersona_IndiceUnicoFiltradoSoloParaNoNulos()
    {
        var i = Assert.Single(Up.OfType<CreateIndexOperation>(), x => x.Table == "Personas" && x.Name == "IX_Personas_Dni");
        Assert.True(i.IsUnique);
        Assert.Equal("[Dni] IS NOT NULL", i.Filter);
    }

    [Fact]
    public void AuditoriaPorSesion_ColumnasAdicionalesOpcionales()
    {
        var t = Tabla("Auditorias");
        foreach (var c in new[] { "FechaUtc", "Resultado", "SesionAuditoriaId" })
            Assert.True(Col(t, c).IsNullable, c);
        Assert.Contains(Up, o => o is CreateTableOperation x && x.Name == "SesionesAuditoria");
    }

    [Fact]
    public void ExcepcionesVehiculo_CompatibilidadConClaveCompuestaYVehiculoManualOpcional()
    {
        var t = Tabla("RepuestoModeloCompatible");
        Assert.Equal(2, t.ForeignKeys.Count);
        Assert.Equal(new[] { "RepuestoId", "ModeloId" }, t.PrimaryKey!.Columns);
        var v = Tabla("Vehiculos");
        Assert.True(Col(v, "MarcaId").IsNullable); Assert.True(Col(v, "ModeloId").IsNullable);
    }

    [Fact]
    public void SinIdentidadesExternas_YConservaInvitacionesYCredencialesLocales()
    {
        Assert.DoesNotContain(Up.OfType<CreateTableOperation>(), t => t.Name == "IdentidadesExternas");
        Assert.Contains(Up.OfType<CreateTableOperation>(), t => t.Name == "InvitacionesCliente");
        Assert.True(Col(Tabla("Usuarios"), "PasswordHash").IsNullable);
    }

    [Fact]
    public void RestriccionesChecksEIndicesFiltradosDelModelo_SeConservanEnLaMigracion()
    {
        var checks = Up.OfType<CreateTableOperation>().Sum(t => t.CheckConstraints.Count)
            + Up.OfType<AddCheckConstraintOperation>().Count();
        Assert.Equal(65, checks);
        Assert.Equal(7, Up.OfType<CreateIndexOperation>().Count(i => i.Filter != null));
    }
}
