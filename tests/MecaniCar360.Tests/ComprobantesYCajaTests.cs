using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using PdfSharp.Pdf.IO;
using Xunit;

namespace MecaniCar360.Tests;

public class ComprobantesYCajaTests
{
    private static OrdenTrabajo Orden() => new()
    {
        Id = 12, IngresoVehiculo = new IngresoVehiculo
        {
            ClienteNombreSnapshot = "Laura Gómez", VehiculoPatenteSnapshot = "AB123CD", VehiculoDescripcionSnapshot = "Volkswagen Gol 2015"
        }
    };

    private static int Paginas(byte[] pdf, string? guardarComo = null)
    {
        if (guardarComo != null && Environment.GetEnvironmentVariable("MC360_PDF_COMPROBANTES") is { Length: > 0 } carpeta)
            File.WriteAllBytes(Path.Combine(carpeta, guardarComo), pdf);
        using var doc = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);
        return doc.PageCount;
    }

    [Fact]
    public void Factura_ConLogoDanadoYTextosLargos_SeGeneraIgual()
    {
        var factura = new Factura
        {
            NumeroFactura = "FAC-20261227-" + new string('a', 32), OrdenTrabajoId = 12, OrdenTrabajo = Orden(), FechaEmision = new DateTime(2026, 12, 27, 10, 0, 0),
            Subtotal = 100_000m, MontoDescuento = 10_000m, Total = 90_000m, Pagos = [new Pago { Monto = 40_000m, Estado = EstadoPago.Pagado }],
            Items = [new FacturaItem { Descripcion = "Cambio de pastillas de freno delanteras con rectificado de discos y prueba en ruta", Cantidad = 1, PrecioUnitario = 100_000m }]
        };
        var negocio = new ConfiguracionNegocio { Nombre = "Taller San Martín", Cuit = "30-12345678-9", Direccion = "Av. Siempreviva 742", Telefono = "11 2345-6789", Logo = [1, 2, 3] };
        Assert.Equal(1, Paginas(ComprobantePdf.Factura(factura, negocio), "factura.pdf"));
        factura.Estado = EstadoFactura.Anulada;
        factura.Items = Enumerable.Range(1, 60).Select(n => new FacturaItem { Descripcion = $"Repuesto {n}", Cantidad = n, PrecioUnitario = 10m }).ToList();
        Assert.True(Paginas(ComprobantePdf.Factura(factura, negocio), "factura-anulada.pdf") >= 2);
    }

    [Fact]
    public void Presupuesto_SeGenera() => Assert.Equal(1, Paginas(ComprobantePdf.Presupuesto(new PresupuestoVersion
    {
        NumeroVersion = 2, Total = 15_000m, FechaEnvio = new DateTime(2026, 12, 27), Presupuesto = new Presupuesto { OrdenTrabajo = Orden() },
        Items = [new PresupuestoVersionItem { Descripcion = "Mano de obra", Cantidad = 1, PrecioUnitario = 15_000m }]
    }, new ConfiguracionNegocio { Nombre = "MecaniCar360" }), "presupuesto.pdf"));

    [Fact]
    public void Partir_NoPierdeTextoNiSuperaElAncho()
    {
        var lineas = ComprobantePdf.Partir("uno dos tres " + new string('x', 25), 10, t => t.Length);
        Assert.All(lineas, l => Assert.True(l.Length <= 10));
        Assert.Equal("unodostres" + new string('x', 25), string.Concat(lineas).Replace(" ", ""));
        Assert.Equal([""], ComprobantePdf.Partir("", 10, t => t.Length));
    }

    [Fact]
    public void Cierre_CalculaLaDiferenciaSoloSobreElEfectivo()
    {
        var cierre = new CierreCaja { Efectivo = 50_000m, TarjetaCredito = 20_000m, Transferencia = 5_000m, FondoInicial = 10_000m, EfectivoContado = 59_000m };
        Assert.Equal(75_000m, cierre.Total);
        Assert.Equal(60_000m, cierre.EfectivoEsperado);
        Assert.Equal(-1_000m, cierre.Diferencia);
        Assert.Equal(-300m, new TotalMedio(MetodoPago.Efectivo, 200m, 500m).Neto);
    }

    [Theory]
    [InlineData(-3, 60, 1)]
    [InlineData(2, 60, 2)]
    [InlineData(99, 60, 3)]
    [InlineData(5, 0, 1)]
    public void Pagina_FueraDeRango_SeAjusta(int pedida, int total, int esperada) => Assert.Equal(esperada, Pagina<int>.Ajustar(pedida, total));

    [Fact]
    public void Busqueda_SeparaPalabrasYAcotaSuCantidad()
    {
        Assert.Equal(["ab123cd", "gómez"], Pagina<int>.Palabras("  ab123cd   gómez "));
        Assert.Equal(5, Pagina<int>.Palabras("a b c d e f g").Length);
        Assert.Empty(Pagina<int>.Palabras(null));
    }
}
