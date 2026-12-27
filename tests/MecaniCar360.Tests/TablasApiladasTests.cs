using System.Text.RegularExpressions;
using Xunit;

namespace MecaniCar360.Tests;

// Las etiquetas del formato apilado deben venir del servidor: no pueden depender de JavaScript.
public class TablasApiladasTests
{
    private static string Fuente(string ruta)
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz != null && !File.Exists(Path.Combine(raiz.FullName, "MecaniCar360.csproj"))) raiz = raiz.Parent;
        Assert.NotNull(raiz);
        return File.ReadAllText(Path.Combine(raiz.FullName, ruta));
    }

    [Theory]
    [InlineData("Views/Factura/Index.cshtml")]
    [InlineData("Views/Caja/Index.cshtml")]
    [InlineData("Views/Factura/MisFacturas.cshtml")]
    [InlineData("Views/Proveedor/Index.cshtml")]
    [InlineData("Views/Servicio/Index.cshtml")]
    [InlineData("Views/OrdenCompra/Index.cshtml")]
    [InlineData("Views/PortalCliente/MisPresupuestos.cshtml")]
    [InlineData("Views/PortalCliente/MisTurnos.cshtml")]
    [InlineData("Views/PortalCliente/MisVehiculos.cshtml")]
    [InlineData("Views/Garantia/_Lista.cshtml")]
    public void CadaCeldaDeDatosLlevaSuEtiquetaDesdeRazor(string vista)
    {
        var html = Fuente(vista);
        Assert.Contains("mc-table--apilada", html);
        var encabezados = Regex.Matches(Regex.Match(html, "<thead.*?</thead>", RegexOptions.Singleline).Value, "<th\\b[^>]*>(.*?)</th>", RegexOptions.Singleline)
            .Count(m => !m.Value.Contains("visually-hidden"));
        var cuerpo = html[html.IndexOf("<tbody", StringComparison.Ordinal)..html.IndexOf("</tbody>", StringComparison.Ordinal)];
        var etiquetadas = Regex.Matches(cuerpo, "<td data-label=\"[^\"]+\"").Count;
        // Cada fila declara una etiqueta por columna de datos (la de acciones no la lleva).
        Assert.Equal(0, etiquetadas % encabezados);
        Assert.True(etiquetadas >= encabezados);
        Assert.Contains("<th scope=\"col\"", html);
    }

    [Fact]
    public void ElScriptYaNoGeneraEtiquetas() =>
        Assert.DoesNotContain("dataset.label", Fuente("wwwroot/js/tablas.js"));
}
