using MecaniCar360.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace MecaniCar360.Tests;

public class BloqueoCuentaOpcionesTests
{
    private sealed class Entorno(string nombre) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = nombre;
        public string ApplicationName { get; set; } = "t";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private static IConfiguration Cfg(params (string, string)[] kv) =>
        new ConfigurationBuilder().AddInMemoryCollection(kv.ToDictionary(x => x.Item1, x => (string?)x.Item2)).Build();

    [Fact]
    public void SinConfiguracion_UsaCincoIntentosYQuinceMinutos()
    {
        var o = BloqueoCuentaOpciones.Leer(Cfg(), new Entorno("Production"));
        Assert.Equal(new BloqueoCuentaOpciones(true, 5, 15), o);
    }

    [Theory]
    [InlineData("0", "15")]
    [InlineData("2", "15")]
    [InlineData("21", "15")]
    [InlineData("5", "0")]
    [InlineData("5", "1441")]
    [InlineData("abc", "x")]
    public void ValoresFueraDeRango_VuelvenAlPredeterminado(string intentos, string minutos)
    {
        var o = BloqueoCuentaOpciones.Leer(Cfg(("Seguridad:BloqueoCuenta:MaxIntentos", intentos), ("Seguridad:BloqueoCuenta:MinutosBloqueo", minutos)), new Entorno("Production"));
        Assert.Equal(5, o.MaxIntentos);
        Assert.Equal(15, o.MinutosBloqueo);
    }

    [Fact]
    public void ValoresValidos_SeRespetan()
    {
        var o = BloqueoCuentaOpciones.Leer(Cfg(("Seguridad:BloqueoCuenta:MaxIntentos", "8"), ("Seguridad:BloqueoCuenta:MinutosBloqueo", "30")), new Entorno("Production"));
        Assert.Equal(new BloqueoCuentaOpciones(true, 8, 30), o);
    }

    [Theory]
    [InlineData("Production", true)]
    [InlineData("Staging", true)]
    [InlineData("Development", false)]
    [InlineData("Testing", false)]
    public void Deshabilitar_SoloEnDesarrolloOPruebas(string entorno, bool habilitadoEsperado) =>
        Assert.Equal(habilitadoEsperado, BloqueoCuentaOpciones.Leer(Cfg(("Seguridad:BloqueoCuenta:Habilitado", "false")), new Entorno(entorno)).Habilitado);
}
