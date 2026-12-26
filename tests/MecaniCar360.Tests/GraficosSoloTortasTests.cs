using MecaniCar360.Helpers;
using MecaniCar360.Models.Enums;
using Xunit;

namespace MecaniCar360.Tests;

public class GraficosSoloTortasTests
{
    [Fact]
    public void EstadosDeOrden_SeMuestranConTextoLegible()
    {
        Assert.Equal("Esperando aprobación", PresentacionOrden.Estado(EstadoOrden.EsperandoAprobacion));
        Assert.Equal("En reparación", PresentacionOrden.Estado(EstadoOrden.EnReparacion));
        foreach (var e in Enum.GetValues<EstadoOrden>()) Assert.DoesNotMatch("[a-z][A-Z]", PresentacionOrden.Estado(e));
    }
}
