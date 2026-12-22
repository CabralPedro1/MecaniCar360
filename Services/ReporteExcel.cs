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

        // ---- Hojas adicionales: mismos datos que la vista y el PDF. Las barras son formato condicional de datos. ----
        void Tabla(string nombre, string[] encabezados, IEnumerable<object[]> filas, int? columnaBarras = null)
        {
            var h = libro.Worksheets.Add(nombre);
            for (var c = 0; c < encabezados.Length; c++) h.Cell(1, c + 1).Value = encabezados[c];
            h.Range(1, 1, 1, encabezados.Length).Style.Font.Bold = true;
            h.Range(1, 1, 1, encabezados.Length).Style.Fill.BackgroundColor = XLColor.LightGray;
            var r = 2;
            foreach (var fila in filas)
            {
                for (var c = 0; c < fila.Length; c++)
                    h.Cell(r, c + 1).Value = fila[c] is string t ? Seguro(t) : XLCellValue.FromObject(fila[c]);
                r++;
            }
            if (columnaBarras != null && r > 2)
                h.Range(2, columnaBarras.Value, r - 1, columnaBarras.Value).AddConditionalFormat().DataBar(XLColor.CornflowerBlue);
            h.Columns(1, encabezados.Length).AdjustToContents();
        }
        Tabla("Estados", new[] { "Estado", "Cantidad", "Porcentaje" },
            m.Estados.Select(e => new object[] { e.Estado.ToString(), e.Cantidad, m.Ingresadas == 0 ? 0m : Math.Round(100m * e.Cantidad / m.Ingresadas, 1) }), 2);
        Tabla("Facturación", new[] { "Concepto", "Importe" }, new[] {
            new object[] { "Facturado", m.Facturado }, new object[] { "Cobrado", m.Cobrado }, new object[] { "Saldo pendiente", m.Saldo } }, 2);
        Tabla("Conceptos", new[] { "Concepto", "Unidades", "Importe aprobado", "Porcentaje" },
            m.Conceptos.Select(c => new object[] { c.Descripcion, c.Cantidad, c.Importe, Math.Round(c.Porcentaje, 1) }), 2);
        Tabla("Mensual", new[] { "Mes", "Órdenes ingresadas", "Facturado" },
            m.Meses.Select(x => new object[] { x.Mes.ToString("yyyy-MM"), x.Ordenes, x.Facturado }), 2);
        Tabla("Mecánicos", new[] { "Mecánico", "Órdenes", "Facturas", "Facturado" },
            m.Mecanicos.Select(x => new object[] { x.Nombre, x.Ordenes, x.Facturas, x.Facturado }), 4);
        Tabla("Repuestos", new[] { "Repuesto", "Consumo registrado (sin diagnóstico)" }, m.RepuestosUsados.Select(x => new object[] { x.Nombre, x.Cantidad }), 2);
        Tabla("Stock crítico", new[] { "Repuesto", "Stock actual", "Stock mínimo" }, m.StockCritico.Select(x => new object[] { x.Nombre, x.Stock, x.Minimo }));
        Tabla("Turnos", new[] { "Estado", "Cantidad" }, m.Turnos.Select(x => new object[] { x.Estado.ToString(), x.Cantidad }), 2);
        var tiempo = libro.Worksheets.Add("Tiempo de reparación");
        tiempo.Cell(1, 1).Value = "Indicador"; tiempo.Cell(1, 2).Value = "Valor";
        tiempo.Range(1, 1, 1, 2).Style.Font.Bold = true; tiempo.Range(1, 1, 1, 2).Style.Fill.BackgroundColor = XLColor.LightGray;
        tiempo.Cell(2, 1).Value = "Promedio de reparación (días)";
        if (m.PromedioReparacionDias != null) tiempo.Cell(2, 2).Value = Math.Round(m.PromedioReparacionDias.Value, 1);
        else tiempo.Cell(2, 2).Value = "Sin órdenes con finalización registrada";
        tiempo.Cell(3, 1).Value = "Órdenes con finalización registrada"; tiempo.Cell(3, 2).Value = m.OrdenesConFinalizacion;
        tiempo.Columns(1, 2).AdjustToContents();
        if (m.Anterior != null)
        {
            var a = m.Anterior;
            Tabla("Comparación", new[] { "Indicador", "Período actual", $"Anterior ({a.Desde:dd/MM/yyyy} a {a.Hasta:dd/MM/yyyy})", "Variación" }, new[] {
                new object[] { "Órdenes ingresadas", m.Ingresadas, a.Ingresadas, ReporteGraficos.Variacion(m.Ingresadas, a.Ingresadas) },
                new object[] { "Órdenes entregadas", m.Entregadas, a.Entregadas, ReporteGraficos.Variacion(m.Entregadas, a.Entregadas) },
                new object[] { "Facturas emitidas", m.Facturas, a.Facturas, ReporteGraficos.Variacion(m.Facturas, a.Facturas) },
                new object[] { "Facturado", m.Facturado, a.Facturado, ReporteGraficos.Variacion(m.Facturado, a.Facturado) },
                new object[] { "Cobrado", m.Cobrado, a.Cobrado, ReporteGraficos.Variacion(m.Cobrado, a.Cobrado) } });
        }

        using var stream = new MemoryStream();
        libro.SaveAs(stream);
        return stream.ToArray();
    }

    /// Un texto libre que empieza con = + - @ se interpretaría como fórmula al abrirlo: se antepone un apóstrofo.
    internal static string Seguro(string texto) => ReporteCsv.Neutralizar(texto);
}
