using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using MecaniCar360.Patterns.State;
using Xunit;
namespace MecaniCar360.Tests;

public class EstadoOrdenStateTests
{
    // Transiciones definitivas. Finalizado es además el cierre técnico de las órdenes cerradas sin reparación o con la
    // reparación cancelada (el CierreOrden distingue el resultado). Aprobado/EnReparación ya no vuelven a EsperandoAprobacion:
    // una ampliación se decide sin cambiar el estado de la orden.
    private static readonly Dictionary<EstadoOrden, EstadoOrden[]> Permitidas = new()
    {
        [EstadoOrden.Pendiente] = [EstadoOrden.Diagnostico, EstadoOrden.Aprobado, EstadoOrden.Finalizado],
        [EstadoOrden.Diagnostico] = [EstadoOrden.EsperandoAprobacion, EstadoOrden.Finalizado],
        [EstadoOrden.EsperandoAprobacion] = [EstadoOrden.EsperandoAprobacion, EstadoOrden.Aprobado, EstadoOrden.Rechazado, EstadoOrden.Finalizado],
        [EstadoOrden.Aprobado] = [EstadoOrden.EnReparacion, EstadoOrden.Finalizado],
        [EstadoOrden.EnReparacion] = [EstadoOrden.Finalizado],
        [EstadoOrden.Finalizado] = [EstadoOrden.Entregado],
        [EstadoOrden.Rechazado] = [EstadoOrden.EsperandoAprobacion, EstadoOrden.Finalizado, EstadoOrden.Entregado],
        [EstadoOrden.Entregado] = [],
    };

    [Fact]
    public void ExisteUnEstadoConcretoPorCadaValorDelEnum()
    {
        foreach (var e in Enum.GetValues<EstadoOrden>())
            Assert.Equal(e, EstadosOrden.Para(e).Estado);
        Assert.Throws<InvalidOperationException>(() => EstadosOrden.Para((EstadoOrden)99));
    }

    [Fact]
    public void MatrizDeTransiciones_ValidasEInvalidas()
    {
        foreach (var origen in Enum.GetValues<EstadoOrden>())
            foreach (var destino in Enum.GetValues<EstadoOrden>())
            {
                var orden = new OrdenTrabajo { Id = 5, EstadoActual = origen };
                var valida = Permitidas[origen].Contains(destino);
                Assert.Equal(valida, orden.Estado.PuedeTransicionarA(destino));
                if (valida)
                {
                    orden.Estado.Transicionar(orden, destino);
                    Assert.Equal(destino, orden.EstadoActual);
                    var h = Assert.Single(orden.HistorialEstados);
                    Assert.Equal((5, destino), (h.OrdenTrabajoId, h.Estado));
                }
                else
                {
                    Assert.Throws<InvalidOperationException>(() => orden.Estado.Transicionar(orden, destino));
                    Assert.Equal(origen, orden.EstadoActual);
                    Assert.Empty(orden.HistorialEstados);
                }
            }
    }

    [Fact]
    public void Capacidades_EquivalenAlasListasAnterioresDeLosServicios()
    {
        var tecnico = new[] { EstadoOrden.Diagnostico, EstadoOrden.EsperandoAprobacion, EstadoOrden.Aprobado, EstadoOrden.EnReparacion, EstadoOrden.Rechazado };
        foreach (var e in Enum.GetValues<EstadoOrden>())
        {
            var s = EstadosOrden.Para(e);
            Assert.Equal(tecnico.Contains(e), s.AdmiteTrabajoTecnico);
            Assert.Equal(tecnico.Contains(e) || e == EstadoOrden.Finalizado, s.AdmiteEvidencias);
            Assert.Equal(e is EstadoOrden.Diagnostico or EstadoOrden.EsperandoAprobacion or EstadoOrden.Aprobado or EstadoOrden.EnReparacion, s.AdmiteSalidaStock);
            Assert.Equal(e is EstadoOrden.Pendiente or EstadoOrden.Diagnostico or EstadoOrden.EsperandoAprobacion or EstadoOrden.Aprobado or EstadoOrden.EnReparacion or EstadoOrden.Rechazado, s.AdmiteCierre);
            Assert.Equal(e is EstadoOrden.Aprobado or EstadoOrden.EnReparacion, s.AdmiteAmpliacion);
            Assert.Equal(e is EstadoOrden.Finalizado or EstadoOrden.Rechazado, s.AdmiteFacturacion);
            Assert.Equal(e is EstadoOrden.Finalizado or EstadoOrden.Rechazado, s.AdmiteEntrega);
            Assert.Equal(e == EstadoOrden.Entregado, s.AdmiteCalificacion);
        }
    }

    [Fact]
    public void OrdenEntregada_ConservaElMensajeDeRechazo()
    {
        var orden = new OrdenTrabajo { EstadoActual = EstadoOrden.Entregado };
        var ex = Assert.Throws<InvalidOperationException>(() => orden.Estado.Transicionar(orden, EstadoOrden.Aprobado));
        Assert.Equal("La orden ya fue entregada y no puede cambiar de estado.", ex.Message);
    }
}
