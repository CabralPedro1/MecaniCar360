using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using MecaniCar360.Models;
using MecaniCar360.Data;
using MecaniCar360.Models.Enums;
using Microsoft.EntityFrameworkCore;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Xunit;

namespace MecaniCar360.Tests;

// Gráficos e indicadores ampliados del reporte: cálculo de porciones y contenido real de PDF, Excel y CSV.
public class ReportesAmpliadosTests
{
    private static ReportesViewModel Modelo() => new()
    {
        Filtro = new ReporteFiltro { Desde = new DateTime(2026, 11, 1), Hasta = new DateTime(2026, 12, 15) },
        Ingresadas = 10, Finalizadas = 6, Entregadas = 4, EnReparacion = 2, Rechazadas = 1,
        Facturas = 3, Facturado = 1500.50m, Cobrado = 1000m, Saldo = 500.50m,
        Estados = Enum.GetValues<EstadoOrden>().Select(e => new ReporteEstado(e, e == EstadoOrden.Entregado ? 4 : e == EstadoOrden.EnReparacion ? 2 : 0)).ToList(),
        Conceptos = Enumerable.Range(1, 8).Select(i => new ReporteConcepto(i == 1 ? "=SUMA(A1)" : $"Concepto {i}", 10 - i, i * 100m) { Porcentaje = 10 }).ToList(),
        Meses = new() { new(new DateTime(2026, 11, 1), 4, 800m), new(new DateTime(2026, 12, 1), 6, 700.50m) },
        Mecanicos = new() { new("Carlos Domínguez", 5, 2, 1200m), new("Sin asignar", 5, 1, 300.50m) },
        OrdenesConFinalizacion = 6, PromedioReparacionDias = 3.46m,
        RepuestosUsados = new() { new("Filtro de aceite", 9), new("Pastillas", 4) },
        StockCritico = new() { new("Bujía", 0, 5) }, TotalStockCritico = 1,
        Turnos = Enum.GetValues<EstadoTurno>().Select(e => new ReporteTurnoEstado(e, (int)e)).ToList(),
        Anterior = new ReporteAnterior(new DateTime(2026, 9, 17), new DateTime(2026, 10, 31), 8, 3, 2, 1000m, 0m)
    };

    [Fact]
    public void Porciones_SumanCien_DescartanCeros_YAsignanColores()
    {
        var p = ReporteGraficos.Porciones(new[] { ("A", 30), ("B", 0), ("C", 70) });
        Assert.Equal(2, p.Count);
        Assert.Equal(100.0, p.Sum(x => x.Porcentaje), 6);
        Assert.NotEqual(p[0].Color, p[1].Color);
        Assert.Empty(ReporteGraficos.Porciones(new[] { ("A", 0) }));
    }

    [Fact]
    public void ConOtros_AgrupaElResto_YNoAgregaOtrosSiNoHaceFalta()
    {
        var datos = Enumerable.Range(1, 8).Select(i => ($"C{i}", 10 - i)).ToList();
        var r = ReporteGraficos.ConOtros(datos, 5);
        Assert.Equal(6, r.Count);
        Assert.Equal(("Otros", 4 + 3 + 2), r[^1]);
        Assert.Equal(datos.Sum(d => d.Item2), r.Sum(d => d.Valor));
        Assert.Equal(3, ReporteGraficos.ConOtros(datos.Take(3), 5).Count);
    }

    [Fact]
    public void Sectores_CubrenLaCircunferenciaCompleta_ElSvgUsaPuntoDecimal()
    {
        var p = ReporteGraficos.Porciones(new[] { ("A", 1), ("B", 2), ("C", 1) });
        var sectores = ReporteGraficos.Sectores(p).ToList();
        Assert.Equal(360.0, sectores.Sum(s => s.Barrido), 6);
        Assert.Equal(-90.0, sectores[0].Inicio);
        var anterior = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("es-AR");
            var ruta = ReporteGraficos.RutaSvg(100, 100, 90, -90, 270);
            Assert.DoesNotContain(",", ruta);
            Assert.Contains(" 0 1 1 ", ruta); // barrido > 180° => arco grande
        }
        finally { CultureInfo.CurrentCulture = anterior; }
    }

    [Theory]
    [InlineData(150, 100, "+50,0%")]
    [InlineData(50, 100, "-50,0%")]
    [InlineData(100, 100, "0,0%")]
    [InlineData(10, 0, "—")]
    public void Variacion_FrenteAlPeriodoAnterior(decimal actual, decimal anterior, string esperado) =>
        Assert.Equal(esperado, ReporteGraficos.Variacion(actual, anterior));

    [Fact]
    public void Pdf_ConTodosLosIndicadores_EsValidoYPagina()
    {
        var m = Modelo();
        var pdf = ReportePdf.Generar(m, new DateTime(2026, 12, 15, 10, 0, 0));
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
        using var doc = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(pdf), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.True(doc.PageCount >= 2);
        // Un único estado con datos => torta de una sola porción: no debe fallar.
        m.Estados = m.Estados.Select(e => e with { Cantidad = e.Estado == EstadoOrden.Entregado ? 3 : 0 }).ToList();
        m.Conceptos.Clear(); m.Meses.Clear(); m.Anterior = null; m.PromedioReparacionDias = null;
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(ReportePdf.Generar(m, DateTime.Now), 0, 4));
    }

    [Fact]
    public void Excel_AgregaHojasConLosMismosDatos_ConservaLaHojaOriginalPrimero()
    {
        var m = Modelo();
        using var libro = new XLWorkbook(new MemoryStream(ReporteExcel.Generar(m, new DateTime(2026, 12, 15))));
        Assert.Equal("Reporte", libro.Worksheets.First().Name);
        foreach (var hoja in new[] { "Estados", "Facturación", "Conceptos", "Mensual", "Mecánicos", "Repuestos", "Stock crítico", "Turnos", "Tiempo de reparación", "Comparación" })
            Assert.True(libro.Worksheets.Contains(hoja), hoja);
        Assert.Equal(m.Estados.Count, libro.Worksheet("Estados").RowsUsed().Count() - 1);
        Assert.Equal(2, libro.Worksheet("Mensual").RowsUsed().Count() - 1);
        Assert.Equal("Carlos Domínguez", libro.Worksheet("Mecánicos").Cell(2, 1).GetString());
        Assert.Equal("Bujía", libro.Worksheet("Stock crítico").Cell(2, 1).GetString());
        // Un texto libre con forma de fórmula no se guarda como fórmula.
        var celda = libro.Worksheet("Conceptos").Cell(2, 1);
        Assert.False(celda.HasFormula);
        Assert.True(celda.Style.IncludeQuotePrefix); // ClosedXML convierte el apóstrofo inicial en prefijo de texto
    }

    [Fact]
    public void Excel_SinPeriodoAnteriorNiDatos_NoFalla()
    {
        var vacio = new ReportesViewModel { Filtro = new ReporteFiltro { Desde = new DateTime(2026, 12, 1), Hasta = new DateTime(2026, 12, 15) } };
        using var libro = new XLWorkbook(new MemoryStream(ReporteExcel.Generar(vacio, DateTime.Now)));
        Assert.False(libro.Worksheets.Contains("Comparación"));
        Assert.Equal("Sin órdenes con finalización registrada", libro.Worksheet("Tiempo de reparación").Cell(2, 2).GetString());
    }

    [Fact]
    public void Csv_TieneBom_SeparadorYNeutralizaFormulas()
    {
        var bytes = ReporteCsv.Generar(Modelo(), new DateTime(2026, 12, 15));
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());
        var texto = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.Contains("Facturado;1500,50", texto);
        Assert.Contains("Carlos Domínguez;5;2;1200,00", texto);
        Assert.DoesNotContain(";=SUMA", texto);
        Assert.DoesNotContain("\r\n=SUMA", texto);
        Assert.Contains("\"\t=SUMA(A1)\"", texto);
        // Las variaciones numéricas no se alteran.
        Assert.Contains("Facturas emitidas;3;2;+50,0%", texto);
    }

    [Theory]
    [InlineData("a;b", "\"a;b\"")]
    [InlineData("di\"jo", "\"di\"\"jo\"")]
    [InlineData("@cmd", "\"\t@cmd\"")]
    [InlineData("-5,0%", "\"\t-5,0%\"")]
    [InlineData("=1+2", "\"\t=1+2\"")]
    [InlineData("  =1+2", "\"\t  =1+2\"")]
    [InlineData("\n=1+2", "\"\t\n=1+2\"")]
    [InlineData("\r=1+2", "\"\t\r=1+2\"")]
    [InlineData("\t=1+2", "\"\t\t=1+2\"")]
    [InlineData("＝1+2", "\"\t＝1+2\"")]
    [InlineData("＋1", "\"\t＋1\"")]
    [InlineData("texto", "texto")]
    public void Csv_EscapaCeldas(string entrada, string esperado) => Assert.Equal(esperado, ReporteCsv.Celda(entrada));

    [Fact]
    public void MesesDelPeriodo_IncluyeMesesParciales_YNoDesbordaEnUltimoMes()
    {
        Assert.Equal(new[] { new DateTime(2026, 11, 1), new DateTime(2026, 12, 1) },
            ReportesService.MesesDelPeriodo(new DateTime(2026, 11, 28), new DateTime(2026, 12, 16)));
        Assert.Equal(new[] { new DateTime(9999, 12, 1) },
            ReportesService.MesesDelPeriodo(new DateTime(9999, 12, 29), new DateTime(9999, 12, 31)));
        Assert.Equal(new[] { new DateTime(2026, 11, 1) },
            ReportesService.MesesDelPeriodo(new DateTime(2026, 11, 1), new DateTime(2026, 12, 1)));
    }

    [Fact]
    public void RepuestosUsados_DistingueCierresYMovimientos_YExcluyeDiagnosticoYNoFinalizadas()
    {
        var desde = new DateTime(2026, 12, 1);
        var fin = desde.AddMonths(1);
        var filtro = new Repuesto { Id = 1, SKU = "F", Nombre = "Filtro" };
        var otro = new Repuesto { Id = 2, SKU = "O", Nombre = "Otro" };
        var normal = new OrdenTrabajo { Id = 1, FechaFin = desde, EstadoActual = EstadoOrden.Entregado };
        // Como en CierreOrdenService: la orden cerrada queda Finalizado sin FechaFin; la fecha está en el cierre.
        var cancelada = new OrdenTrabajo { Id = 2, FechaFin = null, EstadoActual = EstadoOrden.Finalizado };
        var cerradaFuera = new OrdenTrabajo { Id = 5, FechaFin = null, EstadoActual = EstadoOrden.Finalizado };
        var pendiente = new OrdenTrabajo { Id = 3, FechaFin = desde, EstadoActual = EstadoOrden.EnReparacion };
        var fuera = new OrdenTrabajo { Id = 4, FechaFin = fin, EstadoActual = EstadoOrden.Finalizado };
        var cierre = new CierreOrden { OrdenTrabajoId = cancelada.Id, OrdenTrabajo = cancelada, Fecha = desde.AddDays(3) };
        cancelada.Cierre = cierre;
        var cierreFuera = new CierreOrden { OrdenTrabajoId = cerradaFuera.Id, OrdenTrabajo = cerradaFuera, Fecha = fin };
        cerradaFuera.Cierre = cierreFuera;
        var materiales = new[] {
            new CierreOrdenMaterial { CierreOrden = cierre, Repuesto = filtro, RepuestoId = filtro.Id,
                CantidadComprometida = 10, CantidadUtilizada = 3, CantidadReintegrada = 7 },
            new CierreOrdenMaterial { CierreOrden = cierre, Repuesto = otro, RepuestoId = otro.Id,
                CantidadComprometida = 5, CantidadUtilizada = 0, CantidadReintegrada = 5 },
            // Cierre posterior al período: no se cuenta.
            new CierreOrdenMaterial { CierreOrden = cierreFuera, Repuesto = filtro, RepuestoId = filtro.Id,
                CantidadComprometida = 4, CantidadUtilizada = 4, CantidadReintegrada = 0 }
        };
        MovimientoStock M(OrdenTrabajo orden, Repuesto repuesto, int cantidad, TipoMovimientoStock tipo, string? detalle = null) =>
            new() { OrdenTrabajo = orden, OrdenTrabajoId = orden.Id, Repuesto = repuesto, RepuestoId = repuesto.Id,
                Cantidad = cantidad, Tipo = tipo, Observaciones = detalle };
        var movimientos = new[] {
            M(normal, filtro, -6, TipoMovimientoStock.EgresoOrdenTrabajo, "Aprobación de versión #1"),
            M(normal, filtro, 2, TipoMovimientoStock.ReintegroOrdenTrabajo),
            M(normal, filtro, -8, TipoMovimientoStock.EgresoOrdenTrabajo, "Consumible del diagnóstico"),
            M(cancelada, filtro, -10, TipoMovimientoStock.EgresoOrdenTrabajo, "Aprobación de versión #2"),
            M(cancelada, filtro, 7, TipoMovimientoStock.ReintegroOrdenTrabajo),
            M(pendiente, filtro, -9, TipoMovimientoStock.EgresoOrdenTrabajo, "Aprobación de versión #3"),
            M(fuera, filtro, -10, TipoMovimientoStock.EgresoOrdenTrabajo, "Aprobación de versión #4")
        };
        var deCierre = ReportesService.ConsumosDeCierres(materiales.AsQueryable(), desde, fin).ToList();
        var deMovimientos = ReportesService.ConsumosDeMovimientos(movimientos.AsQueryable(), desde, fin).ToList();
        Assert.Equal(3L, Assert.Single(deCierre).Cantidad);
        Assert.Equal(4L, Assert.Single(deMovimientos).Cantidad);
        Assert.Equal(new ReporteRepuesto("Filtro", 7L), Assert.Single(ReportesService.ResumirConsumos(deCierre.Concat(deMovimientos))));
    }

    [Fact]
    public void ConsultasDeConsumo_TraduciblesASqlServer_SinAbrirConexion()
    {
        var opciones = new DbContextOptionsBuilder<MecaniCarContext>()
            .UseSqlServer("Server=localhost;Database=MecaniCar360Pruebas;Integrated Security=true;TrustServerCertificate=true")
            .Options;
        using var db = new MecaniCarContext(opciones);
        var desde = new DateTime(2026, 12, 1);
        var fin = desde.AddMonths(1);
        var cierre = ReportesService.ConsumosDeCierres(db.CierreOrdenMateriales.AsNoTracking(), desde, fin).ToQueryString();
        var normal = ReportesService.ConsumosDeMovimientos(db.MovimientosStock.AsNoTracking(), desde, fin).ToQueryString();
        Assert.Contains("CantidadUtilizada", cierre);
        Assert.Contains("SUM(", normal);
        Assert.Contains("CierresOrden", normal);
    }

}
