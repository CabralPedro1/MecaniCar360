using MecaniCar360.Data;
using Xunit;

namespace MecaniCar360.Tests;

public class ControlHistorialMigracionesTests
{
    private static readonly string[] Conocidas = { "20261217012633_InitialCreate" };
    private const string Anterior = ControlHistorialMigraciones.MarcadorHistorialAnterior;

    private static ResultadoControlHistorial Ev(bool existe, bool tablas, bool historial, params string[] aplicadas) =>
        ControlHistorialMigraciones.Evaluar(existe, tablas, historial, aplicadas, Conocidas);

    [Fact] public void BaseInexistente_EsNueva() => Assert.Equal(EstadoHistorialMigraciones.BaseNueva, Ev(false, false, false).Estado);
    [Fact] public void BaseVaciaSinTablas_EsNueva() { var r = Ev(true, false, false); Assert.Equal(EstadoHistorialMigraciones.BaseNueva, r.Estado); Assert.True(r.PuedeMigrar); }
    [Fact] public void HistorialConsolidado_EsConsolidada() { var r = Ev(true, true, true, Conocidas); Assert.Equal(EstadoHistorialMigraciones.Consolidada, r.Estado); Assert.True(r.PuedeMigrar); }

    [Fact]
    public void BaseConsolidadaSinLaIncremental_PuedeMigrar()
    {
        var r = ControlHistorialMigraciones.Evaluar(true, true, true, Conocidas,
            new[] { Conocidas[0], "20261226003000_CatalogoServicios" });
        Assert.Equal(EstadoHistorialMigraciones.Consolidada, r.Estado);
        Assert.True(r.PuedeMigrar);
    }

    [Fact]
    public void HistorialAnterior_SeRechazaConDiagnosticoComprensible()
    {
        var r = Ev(true, true, true, Anterior, "20260911025223_DiagnosticoUnicoPorOrden", "20261216054617_CambioEmailClienteAutoservicio");
        Assert.Equal(EstadoHistorialMigraciones.HistorialAnterior, r.Estado);
        Assert.False(r.PuedeMigrar);
        Assert.Contains("anterior a la consolidación", r.Diagnostico);
        Assert.Contains("No se modificó", r.Diagnostico);
        Assert.Contains("respaldo/pre-consolidacion-migraciones", r.Diagnostico);
    }

    [Fact] public void HistorialMezclado_EsDesconocido() => Assert.Equal(EstadoHistorialMigraciones.Desconocido, Ev(true, true, true, Anterior, Conocidas[0]).Estado);
    [Fact] public void HistorialAjeno_EsDesconocido() { var r = Ev(true, true, true, "20200101000000_Otra"); Assert.Equal(EstadoHistorialMigraciones.Desconocido, r.Estado); Assert.False(r.PuedeMigrar); }
    [Fact] public void TablasSinHistorial_EsDesconocido() => Assert.Equal(EstadoHistorialMigraciones.Desconocido, Ev(true, true, false).Estado);
    [Fact] public void HistorialSinTablas_EsDesconocido() => Assert.Equal(EstadoHistorialMigraciones.Desconocido, Ev(true, false, true, Conocidas).Estado);
    [Fact] public void TablasConHistorialVacio_EsDesconocido() => Assert.Equal(EstadoHistorialMigraciones.Desconocido, Ev(true, true, true).Estado);

    [Fact]
    public void Excepcion_PropagaElDiagnostico()
    {
        var r = Ev(true, true, true, Anterior);
        var ex = new BaseIncompatibleException(r);
        Assert.Equal(r.Diagnostico, ex.Message);
    }
}
