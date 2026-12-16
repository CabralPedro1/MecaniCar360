using System.Reflection;
using Xunit;

namespace MecaniCar360.Tests;

/// <summary>
/// Las clases SQL de seguridad comparten una única base descartable y alteran a propósito tablas protegidas por DVH/DVV
/// (y las restauran). xUnit ejecuta en paralelo las clases sin colección común, de modo que una verificación de integridad
/// podía observar la alteración transitoria de otra clase. Se serializan sólo estas clases; el resto sigue en paralelo.
/// </summary>
[CollectionDefinition(Nombre)]
public sealed class BaseSeguridadCompartida
{
    public const string Nombre = "BaseSeguridadCompartida";
}

public sealed class BaseSeguridadCompartidaTests
{
    [Fact]
    public void ClasesSqlDeSeguridad_CompartenColeccionParaNoSolaparseSobreLaMismaBase()
    {
        foreach (var t in new[] { typeof(SeguridadCatalogoSqlTests), typeof(PermisosIndividualesSqlTests) })
            Assert.Equal(BaseSeguridadCompartida.Nombre, t.GetCustomAttributesData().Where(a => a.AttributeType == typeof(CollectionAttribute)).Select(a => (string?)a.ConstructorArguments[0].Value).SingleOrDefault());
    }
}
