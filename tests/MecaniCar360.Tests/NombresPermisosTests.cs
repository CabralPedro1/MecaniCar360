using MecaniCar360.Helpers;
using MecaniCar360.Services;
using Xunit;

namespace MecaniCar360.Tests;

/// <summary>Las denominaciones descriptivas son sólo presentación: cubren el catálogo y no alteran los identificadores.</summary>
public class NombresPermisosTests
{
    [Fact]
    public void CadaPatenteClasificadaTieneDenominacionDescriptivaPropia()
    {
        var clasificadas = PoliticaPermisosIndividuales.Clasificadas.ToList();
        Assert.Equal(85, clasificadas.Count);
        Assert.True(clasificadas.ToHashSet().SetEquals(NombresPermisos.Catalogadas), "El catálogo de denominaciones debe coincidir con las patentes clasificadas.");
        Assert.All(clasificadas, p => Assert.NotEqual(p, NombresPermisos.Nombre(p)));
        Assert.Equal(clasificadas.Count, clasificadas.Select(NombresPermisos.Nombre).Distinct().Count());
    }

    [Fact]
    public void LasDenominacionesAcordadasYElModuloSeResuelven()
    {
        Assert.Equal("Emitir facturas", NombresPermisos.Nombre("FACTURA_CREAR"));
        Assert.Equal("Administrar permisos individuales", NombresPermisos.Nombre("USUARIO_PERMISOS_ADMINISTRAR"));
        Assert.Equal("Facturación", NombresPermisos.NombreModulo("FACTURA"));
        Assert.Equal("DESCONOCIDA_X", NombresPermisos.Nombre("DESCONOCIDA_X"));
    }
}
