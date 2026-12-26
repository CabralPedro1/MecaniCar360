using MecaniCar360.Data;
using MecaniCar360.Models.ViewModels;
using Xunit;

namespace MecaniCar360.Tests;

public class ExclusividadClienteTests
{
    [Theory]
    [InlineData("ADMIN")]
    [InlineData("CAJA")]
    [InlineData("MECANICO")]
    [InlineData("STOCK")]
    [InlineData("ROL_INTERNO_FUTURO")]
    public void ClienteConCualquierOtroRol_EsIncompatible_EnAmbosOrdenes(string otro)
    {
        Assert.True(ReglaExclusividadCliente.EsCombinacionIncompatible(new[] { "CLIENTE", otro }));
        Assert.True(ReglaExclusividadCliente.EsCombinacionIncompatible(new[] { otro, "cliente" }));
    }

    [Fact]
    public void RolesInternosEntreSi_ClienteSolo_YSinRoles_SonCompatibles()
    {
        Assert.False(ReglaExclusividadCliente.EsCombinacionIncompatible(new[] { "CAJA", "STOCK", "MECANICO" }));
        Assert.False(ReglaExclusividadCliente.EsCombinacionIncompatible(new[] { "CLIENTE" }));
        Assert.False(ReglaExclusividadCliente.EsCombinacionIncompatible(Array.Empty<string>()));
    }

    [Fact]
    public void RechazoDeAsignacionTieneOperacionAuditable() =>
        Assert.Equal("Administración", CatalogoAuditoria.Describir("ROL_ASIGNACION_RECHAZADA").Modulo);
}
