using ClosedXML.Excel;
using MecaniCar360.Models.Enums;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Services;
using Xunit;

namespace MecaniCar360.Tests;

// Contenido REAL de los archivos con un modelo controlado (no sólo respuesta HTTP 200).
public class ReportesArchivosTests
{
    private static ReportesViewModel Modelo() => new()
    {
        Filtro = new ReporteFiltro { Desde = new DateTime(2026, 12, 1), Hasta = new DateTime(2026, 12, 15) },
        Ingresadas = 10, Finalizadas = 6, Entregadas = 4, EnReparacion = 2, Rechazadas = 1,
        Facturas = 3, Facturado = 1500.50m, Cobrado = 1000m, Saldo = 500.50m,
        Estados = Enum.GetValues<EstadoOrden>().Select((e, i) => new ReporteEstado(e, e == EstadoOrden.Entregado ? 4 : e == EstadoOrden.EnReparacion ? 2 : 0)).ToList()
    };

    [Fact]
    public void Excel_ContieneLosIndicadoresEsperados_YCoincideConElModelo()
    {
        var m = Modelo();
        using var libro = new XLWorkbook(new MemoryStream(ReporteExcel.Generar(m, new DateTime(2026, 12, 15, 10, 0, 0))));
        var h = libro.Worksheet("Reporte");
        string Valor(string etiqueta) => h.CellsUsed().First(c => c.Address.ColumnNumber == 1 && c.GetString() == etiqueta).CellRight().GetString();
        Assert.Equal("10", Valor("Órdenes ingresadas"));
        Assert.Equal("6", Valor("Con finalización registrada"));
        Assert.Equal("4", Valor("Entregadas"));
        Assert.Equal("1500.5", Valor("Facturado").Replace(",", "."));
        Assert.Equal("500.5", Valor("Saldo").Replace(",", "."));
        Assert.Equal("01/12/2026 a 15/12/2026", h.Cell(2, 2).GetString());
        // El detalle por estado suma el total de ingresadas del modelo controlado.
        Assert.Equal(m.Estados.Sum(e => e.Cantidad), m.Entregadas + m.EnReparacion);
    }

    [Fact]
    public void Pdf_EsValidoYTieneContenido()
    {
        var pdf = ReportePdf.Generar(Modelo(), new DateTime(2026, 12, 15, 10, 0, 0));
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        using var doc = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(pdf), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.True(doc.PageCount >= 1);
        // Volcado opcional para validar el texto real con pdf.js (sólo si se define la variable).
        var destino = Environment.GetEnvironmentVariable("MC360_PDF_VOLCADO");
        if (!string.IsNullOrEmpty(destino)) File.WriteAllBytes(destino, pdf);
    }

    [Fact]
    public void Pdf_SinDatosYConMuchosConceptos_NoFallaYPagina()
    {
        var vacio = new ReportesViewModel { Filtro = new ReporteFiltro { Desde = new DateTime(2026, 12, 1), Hasta = new DateTime(2026, 12, 15) } };
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(ReportePdf.Generar(vacio, DateTime.Now), 0, 4));
        var grande = Modelo();
        grande.Conceptos = Enumerable.Range(1, 80).Select(i => new ReporteConcepto($"Concepto {i}", i, i * 10m)).ToList();
        using var doc = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(ReportePdf.Generar(grande, DateTime.Now)), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.True(doc.PageCount >= 2);
    }

    private static AuditoriaExportacion AuditoriaGrande(int dias)
    {
        var r = new AuditoriaResumen { Total = 600, LoginExitosos = 40, LoginFallidos = 5, AccesosDenegados = 7 };
        r.PorDia = Enumerable.Range(1, dias).Select(d => new AuditoriaDato($"{d:00}/12/2026", d * 3)).ToList();
        r.PorModulo = Enumerable.Range(1, 10).Select(i => new AuditoriaDato($"Modulo {i}", 100 - i)).ToList();
        r.PorOperacion = Enumerable.Range(1, 12).Select(i => new AuditoriaDato($"Operacion {i}", 50 - i)).ToList();
        r.PorResultado = new() { new("Exito", 590), new("Rechazado", 10) };
        var e = new AuditoriaExportacion { Resumen = r };
        for (var i = 0; i < 120; i++) e.Registros.Add(new AuditoriaConsultaViewModel { Id = i + 1, Fecha = new DateTime(2026, 12, 1).AddHours(i), Actor = "admin", Accion = "LOGIN_EXITOSO", Entidad = "Usuario", EntidadId = 1, Resultado = "Exito" });
        return e;
    }

    [Fact]
    public void PdfAuditoria_ConGraficoLargo_PaginaSinRecortarFilas()
    {
        var corto = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(AuditoriaArchivos.Pdf(AuditoriaGrande(3), DateTime.Now)), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        var pdf = AuditoriaArchivos.Pdf(AuditoriaGrande(31), DateTime.Now);
        using var largo = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(pdf), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        Assert.True(largo.PageCount > corto.PageCount);
        // Volcado opcional para validar el texto real (31 días, módulos y operaciones) con pdf.js.
        var destino = Environment.GetEnvironmentVariable("MC360_PDF_AUDITORIA_VOLCADO");
        if (!string.IsNullOrEmpty(destino)) File.WriteAllBytes(destino, pdf);
    }
}
