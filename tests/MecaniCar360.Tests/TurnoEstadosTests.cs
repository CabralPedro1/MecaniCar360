using MecaniCar360.Controllers;
using MecaniCar360.Helpers;
using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using MecaniCar360.Services;
using Xunit;
namespace MecaniCar360.Tests;

public class TurnoEstadosTests
{
    [Fact]
    public void EstadosDeTurno_SonLosCuatroVigentesConValoresPersistidosFijos()
    {
        Assert.Equal(new[] { "Confirmado", "Finalizado", "Cancelado", "ClienteAusente" }, Enum.GetNames<EstadoTurno>());
        Assert.Equal(new[] { 1, 2, 3, 4 }, Enum.GetValues<EstadoTurno>().Select(e => (int)e).ToArray());
        Assert.Equal(EstadoTurno.Confirmado, new Turno().Estado);
        Assert.False(Enum.IsDefined(typeof(EstadoTurno), 0));
    }

    [Fact]
    public void NoExisteLaConfirmacionDeTurnos_ElAltaYaNaceConfirmado()
    {
        Assert.Null(typeof(TurnoService).GetMethod("ConfirmarAsync"));
        Assert.Null(typeof(TurnoController).GetMethod("Confirmar"));
    }

    [Fact]
    public void ValorHistoricoRetirado_NoSeMuestraComoEstadoDelModelo()
    {
        Assert.Equal("Estado histórico retirado", PresentacionTurno.Estado((EstadoTurno)0));
        Assert.Equal("Confirmado", PresentacionTurno.Estado(EstadoTurno.Confirmado));
    }
}
