using System.Text.RegularExpressions;
using Xunit;

namespace MecaniCar360.Tests;

// «Vehículos en taller» cuenta ingresos sin egreso: su destino y su permiso son los de En taller, no los de Órdenes.
public class DashboardDestinosTests
{
    private static string Fuente(string ruta)
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz != null && !File.Exists(Path.Combine(raiz.FullName, "MecaniCar360.csproj"))) raiz = raiz.Parent;
        Assert.NotNull(raiz);
        return File.ReadAllText(Path.Combine(raiz.FullName, ruta));
    }

    [Fact]
    public void ElAccesoVehiculosEnTallerDependeDeIngresoVer() =>
        Assert.Matches(new Regex("\\(\"Vehículos en taller\", \"IngresoVehiculo\", \"EnTaller\", \"INGRESO_VER\"\\)"),
            Fuente("Services/DashboardService.cs"));

    [Fact]
    public void LaTarjetaEnlazaAEnTallerYNoAOrdenes()
    {
        var vista = Fuente("Views/Dashboard/Index.cshtml");
        Assert.Contains("var enTaller = Destino(\"Vehículos en taller\", \"IngresoVehiculo\", \"EnTaller\");", vista);
        Assert.Contains("(\"Vehículos en taller\", Model.EnTaller.ToString(), enTaller)", vista);
        Assert.DoesNotContain("(\"Vehículos en taller\", Model.EnTaller.ToString(), ordenes)", vista);
    }

    [Fact]
    public void ElPermisoDeOrdenesNoHabilitaElEnlaceDeEnTaller()
    {
        // El destino se resuelve por el nombre del acceso, y cada nombre lleva su propia patente en el servicio.
        var servicio = Fuente("Services/DashboardService.cs");
        Assert.Contains("(\"Órdenes\", \"OrdenTrabajo\", \"Index\", \"ORDEN_VER\")", servicio);
        Assert.Contains("\"INGRESO_VER\"", servicio);
    }
}
