using ClosedXML.Excel;
using MecaniCar360.Models.ViewModels;

namespace MecaniCar360.Services;

/// Exportación del reporte a hoja de cálculo (.xlsx).
public static class ReporteExcel
{
    public static byte[] Generar(ReportesViewModel m, DateTime generado)
    {
        using var libro = new XLWorkbook();
        var hoja = libro.Worksheets.Add("Reporte");

        hoja.Cell(1, 1).Value = "MecaniCar360 - Rendimiento del taller";
        hoja.Cell(1, 1).Style.Font.Bold = true;
        hoja.Cell(1, 1).Style.Font.FontSize = 14;

        hoja.Cell(2, 1).Value = "Período";
        hoja.Cell(2, 2).Value = $"{m.Filtro.Desde:dd/MM/yyyy} a {m.Filtro.Hasta:dd/MM/yyyy}";
        hoja.Cell(3, 1).Value = "Generado";
        hoja.Cell(3, 2).Value = generado.ToString("dd/MM/yyyy HH:mm");

        var f = 5;
        hoja.Cell(f, 1).Value = "Indicador";
        hoja.Cell(f, 2).Value = "Valor";
        hoja.Range(f, 1, f, 2).Style.Font.Bold = true;
        hoja.Range(f, 1, f, 2).Style.Fill.BackgroundColor = XLColor.LightGray;
        f++;

        void Fila(string etiqueta, object valor)
        {
            hoja.Cell(f, 1).Value = etiqueta;
            hoja.Cell(f, 2).Value = XLCellValue.FromObject(valor);
            f++;
        }

        Fila("Órdenes ingresadas", m.Ingresadas);
        Fila("Con finalización registrada", m.Finalizadas);
        Fila("Entregadas", m.Entregadas);
        Fila("En reparación", m.EnReparacion);
        Fila("Rechazadas", m.Rechazadas);
        Fila("Facturas emitidas", m.Facturas);
        Fila("Facturado", m.Facturado);
        Fila("Cobrado", m.Cobrado);
        Fila("Saldo", m.Saldo);

        f++;
        hoja.Cell(f, 1).Value = "Estado";
        hoja.Cell(f, 2).Value = "Cantidad";
        hoja.Range(f, 1, f, 2).Style.Font.Bold = true;
        hoja.Range(f, 1, f, 2).Style.Fill.BackgroundColor = XLColor.LightGray;
        f++;

        foreach (var e in m.Estados)
        {
            hoja.Cell(f, 1).Value = e.Estado.ToString();
            hoja.Cell(f, 2).Value = e.Cantidad;
            f++;
        }

        hoja.Columns(1, 2).AdjustToContents();

        using var stream = new MemoryStream();
        libro.SaveAs(stream);
        return stream.ToArray();
    }
}
