using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Xunit;

namespace MecaniCar360.Tests;

// Las tortas de auditoría reparten todos los eventos del filtro, aunque haya más categorías de las que se muestran.
public class AuditoriaPorcentajesTests
{
    [Fact]
    public void DiezOperaciones_LasPorcionesSumanTodosLosEventos()
    {
        var acciones = CatalogoAuditoria.Operaciones.Take(10).Select(o => (o.Codigo, 1)).ToList();
        var datos = AuditoriaResumen.Operaciones(acciones);
        Assert.Equal(10, datos.Count);
        Verificar(AuditoriaResumen.Porciones(datos));
    }

    [Fact]
    public void UsuariosRecortados_CompletanConElTotalDeEventosConUsuario()
    {
        // El servicio trae los ocho usuarios principales y el total de eventos con usuario.
        var datos = Enumerable.Range(1, 8).Select(i => new AuditoriaDato($"usuario{i}", 1)).ToList();
        Verificar(AuditoriaResumen.Porciones(datos, 10));
    }

    private static void Verificar(List<ReportePorcion> porciones)
    {
        Assert.Equal(6, porciones.Count);
        Assert.All(porciones.Take(5), p => Assert.Equal((1m, 10.0), ((decimal)p.Valor, Math.Round(p.Porcentaje, 6))));
        Assert.Equal(("Otros", 5m, 50.0), (porciones[5].Etiqueta, (decimal)porciones[5].Valor, Math.Round(porciones[5].Porcentaje, 6)));
        Assert.Equal(10m, porciones.Sum(p => (decimal)p.Valor));
        Assert.Equal(100.0, porciones.Sum(p => p.Porcentaje), 6);
    }

    [Fact]
    public void SinResto_NoApareceOtros()
    {
        var porciones = AuditoriaResumen.Porciones(new[] { new AuditoriaDato("Rechazado", 1), new AuditoriaDato("Exito", 3) });
        Assert.Equal(new[] { "Éxito", "Rechazado" }, porciones.Select(p => p.Etiqueta));
        Assert.Empty(AuditoriaResumen.Porciones(Array.Empty<AuditoriaDato>()));
    }
}
