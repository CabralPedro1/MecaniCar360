using System.Globalization;
using MecaniCar360.Models;
using MecaniCar360.Models.ViewModels;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
namespace MecaniCar360.Services;

public static class ReportePdf
{
    // El despliegue actual es Windows. No se solicitan fuentes ni recursos remotos.
    static ReportePdf() { GlobalFontSettings.UseWindowsFontsUnderWindows = true; }
    public static byte[] Generar(ReportesViewModel m, DateTime generado)
    {
        using var doc = new PdfDocument();
        doc.Info.Title = "MecaniCar360 - Rendimiento del taller";
        var ar = CultureInfo.GetCultureInfo("es-AR");
        var normal = new XFont("Arial", 11); var titulo = new XFont("Arial", 20, XFontStyleEx.Bold);
        var negrita = new XFont("Arial", 12, XFontStyleEx.Bold);
        XGraphics? g = null; double y = 50;
        void NuevaPagina()
        {
            g?.Dispose();
            var pagina = doc.AddPage(); pagina.Size = PdfSharp.PageSize.A4;
            g = XGraphics.FromPdfPage(pagina); y = 50;
        }
        void Espacio(double alto) { if (y + alto > 790) NuevaPagina(); }
        void Linea(string texto, XFont? fuente = null) { Espacio(24); g!.DrawString(texto, fuente ?? normal, XBrushes.Black, new XPoint(40, y)); y += 24; }
        string Dinero(decimal v) => "$ " + v.ToString("N2", ar);
        NuevaPagina();
        Linea("MecaniCar360", titulo);
        Linea("Reporte de rendimiento del taller", negrita);
        Linea($"Período: {m.Filtro.Desde:dd/MM/yyyy} a {m.Filtro.Hasta:dd/MM/yyyy}");
        Linea($"Generado: {generado:dd/MM/yyyy HH:mm}");
        y += 10;
        Linea($"Órdenes ingresadas: {m.Ingresadas}");
        Linea($"Con finalización registrada: {m.Finalizadas} ({m.PorcentajeFinalizadas.ToString("N1", ar)}%)");
        Linea($"Entregadas: {m.Entregadas} ({m.PorcentajeEntregadas.ToString("N1", ar)}%)");
        Linea($"En reparación: {m.EnReparacion} | Rechazadas: {m.Rechazadas}");
        Linea("Cohorte por fecha de inicio; estado actual a la fecha de consulta.");
        Linea($"De {m.Ingresadas} órdenes ingresadas, {m.Finalizadas} finalizaron y {m.Entregadas} se entregaron.");
        y += 15; Linea("Distribución actual por estado", negrita);
        var max = Math.Max(1, m.Estados.Count == 0 ? 0 : m.Estados.Max(e => e.Cantidad));
        foreach (var e in m.Estados)
        {
            Espacio(30);
            g!.DrawString(e.Estado.ToString(), normal, XBrushes.Black, new XPoint(40, y));
            g.DrawRectangle(XBrushes.SteelBlue, 205, y - 11, 230.0 * e.Cantidad / max, 14);
            g.DrawString(e.Cantidad.ToString(), normal, XBrushes.Black, new XPoint(455, y));
            y += 30;
        }
        y += 15;
        Linea("Los valores en cero representan ausencia de órdenes en ese estado.");
        Linea("Las finalizadas incluyen las entregadas con fecha de fin registrada.");
        y += 15; Linea("Facturación y cobranzas", negrita);
        Linea($"Facturas emitidas en el período: {m.Facturas}");
        Linea($"Facturado: {Dinero(m.Facturado)}");
        Linea($"Cobrado: {Dinero(m.Cobrado)}");
        Linea($"Saldo pendiente: {Dinero(m.Saldo)}");
        if (m.Facturas == 0) Linea("Sin facturas emitidas en el período seleccionado.");
        if (m.Conceptos.Count > 0)
        {
            y += 10; Linea("Detalle por concepto", negrita);
            foreach (var c in m.Conceptos)
            {
                Espacio(22);
                g!.DrawString(c.Descripcion, normal, XBrushes.Black, new XPoint(40, y));
                g.DrawString(c.Cantidad.ToString(), normal, XBrushes.Black, new XPoint(330, y));
                g.DrawString(Dinero(c.Importe), normal, XBrushes.Black, new XPoint(390, y));
                y += 22;
            }
        }

        // ---- Gráficos e indicadores ampliados ----
        string Recortar(string t, int n) => t.Length <= n ? t : t[..(n - 1)] + "…";
        string Mes(DateTime d) => d.ToString("MMM yyyy", ar);
        void Torta(string titulo, List<ReportePorcion> porciones)
        {
            var alto = Math.Max(150, porciones.Count * 20 + 10);
            Espacio((porciones.Count == 0 ? 60 : alto + 50)); // el título no queda solo al pie de una página
            y += 15; Linea(titulo, negrita);
            if (porciones.Count == 0) { Linea("Sin datos para este período."); return; }
            Espacio(alto + 10);
            var cx = 110.0; var cy = y + 70;
            if (porciones.Count == 1) g!.DrawEllipse(Pincel(porciones[0].Color), cx - 70, cy - 70, 140, 140);
            else foreach (var s in ReporteGraficos.Sectores(porciones))
                g!.DrawPie(Pincel(s.Porcion.Color), cx - 70, cy - 70, 140, 140, s.Inicio, s.Barrido);
            var ly = y + 12;
            foreach (var p in porciones)
            {
                g!.DrawRectangle(Pincel(p.Color), 210, ly - 9, 10, 10);
                g.DrawString($"{Recortar(p.Etiqueta, 34)}: {p.Valor} ({p.Porcentaje.ToString("N1", ar)}%)", normal, XBrushes.Black, new XPoint(226, ly));
                ly += 20;
            }
            y += alto;
        }
        void Barras(string titulo, IReadOnlyList<(string Etiqueta, decimal Valor, string Texto)> datos, XBrush color)
        {
            Espacio(60 + 26 * Math.Min(datos.Count, 3)); // el título no queda solo al pie de una página
            y += 15; Linea(titulo, negrita);
            if (datos.Count == 0 || datos.All(d => d.Valor == 0)) { Linea("Sin datos para este período."); return; }
            var tope = datos.Max(d => d.Valor);
            foreach (var d in datos)
            {
                Espacio(26);
                g!.DrawString(Recortar(d.Etiqueta, 24), normal, XBrushes.Black, new XPoint(40, y));
                var ancho = (double)(200m * d.Valor / tope);
                if (ancho > 0) g.DrawRectangle(color, 205, y - 11, ancho, 14);
                g.DrawString(d.Texto, normal, XBrushes.Black, new XPoint(205 + ancho + 6, y));
                y += 26;
            }
        }
        void Fila(params (string Texto, double X)[] celdas)
        {
            Espacio(22);
            foreach (var c in celdas) g!.DrawString(Recortar(c.Texto, 40), normal, XBrushes.Black, new XPoint(c.X, y));
            y += 22;
        }

        y += 20; Linea("Gráficos e indicadores adicionales", titulo);
        Torta("Composición por estado (torta)", ReporteGraficos.Porciones(m.Estados.Select(e => (e.Estado.ToString(), e.Cantidad))));
        Torta("Conceptos más frecuentes (torta, 5 principales y Otros)",
            ReporteGraficos.Porciones(ReporteGraficos.ConOtros(m.Conceptos.Select(c => (c.Descripcion, c.Cantidad)), 5)));
        Barras("Facturado, cobrado y saldo", new[] { ("Facturado", m.Facturado, Dinero(m.Facturado)), ("Cobrado", m.Cobrado, Dinero(m.Cobrado)),
            ("Saldo pendiente", m.Saldo, Dinero(m.Saldo)) }, XBrushes.SteelBlue);
        Barras("Órdenes ingresadas por mes", m.Meses.Select(x => (Mes(x.Mes), (decimal)x.Ordenes, x.Ordenes.ToString())).ToList(), XBrushes.SteelBlue);
        Barras("Facturado por mes", m.Meses.Select(x => (Mes(x.Mes), x.Facturado, Dinero(x.Facturado))).ToList(), XBrushes.SeaGreen);
        Linea("Los meses de los extremos pueden estar incompletos si el período no los abarca.");
        y += 15; Linea("Órdenes y facturación por mecánico", negrita);
        if (m.Mecanicos.Count == 0) Linea("Sin órdenes ni facturas en el período.");
        else
        {
            Fila(("Mecánico", 40), ("Órdenes", 270), ("Facturas", 335), ("Facturado", 410));
            foreach (var x in m.Mecanicos) Fila((x.Nombre, 40), (x.Ordenes.ToString(), 270), (x.Facturas.ToString(), 335), (Dinero(x.Facturado), 410));
        }
        y += 15; Linea("Tiempo promedio de reparación", negrita);
        Linea(m.PromedioReparacionDias == null ? "Sin órdenes con finalización registrada en el período."
            : $"{m.PromedioReparacionDias.Value.ToString("N1", ar)} días (sobre {m.OrdenesConFinalizacion} órdenes con fin registrado)");
        y += 15; Linea("Repuestos más usados (trabajos finalizados del período)", negrita);
        Linea("Cierres: material utilizado; circuito normal: egresos netos de reintegros.");
        Linea("Se excluyen los consumibles del diagnóstico.");
        if (m.RepuestosUsados.Count == 0) Linea("Sin repuestos en trabajos finalizados del período.");
        else foreach (var x in m.RepuestosUsados) Fila((x.Nombre, 40), (x.Cantidad.ToString(), 400));
        y += 15; Linea("Repuestos con stock crítico (situación actual)", negrita);
        if (m.StockCritico.Count == 0) Linea("No hay repuestos activos en o bajo el stock mínimo.");
        else
        {
            Fila(("Repuesto", 40), ("Stock", 330), ("Mínimo", 400));
            foreach (var x in m.StockCritico) Fila((x.Nombre, 40), (x.Stock.ToString(), 330), (x.Minimo.ToString(), 400));
            if (m.TotalStockCritico > m.StockCritico.Count) Linea($"Se muestran {m.StockCritico.Count} de {m.TotalStockCritico}.");
        }
        Barras("Turnos del período por estado", m.Turnos.Select(x => (x.Estado.ToString(), (decimal)x.Cantidad, x.Cantidad.ToString())).ToList(), XBrushes.DarkOrange);
        if (m.Anterior != null)
        {
            var a = m.Anterior;
            y += 15; Linea($"Comparación con el período anterior ({a.Desde:dd/MM/yyyy} a {a.Hasta:dd/MM/yyyy})", negrita);
            Fila(("Indicador", 40), ("Actual", 250), ("Anterior", 340), ("Variación", 450));
            Fila(("Órdenes ingresadas", 40), (m.Ingresadas.ToString(), 250), (a.Ingresadas.ToString(), 340), (ReporteGraficos.Variacion(m.Ingresadas, a.Ingresadas), 450));
            Fila(("Órdenes entregadas", 40), (m.Entregadas.ToString(), 250), (a.Entregadas.ToString(), 340), (ReporteGraficos.Variacion(m.Entregadas, a.Entregadas), 450));
            Fila(("Facturas emitidas", 40), (m.Facturas.ToString(), 250), (a.Facturas.ToString(), 340), (ReporteGraficos.Variacion(m.Facturas, a.Facturas), 450));
            Fila(("Facturado", 40), (Dinero(m.Facturado), 250), (Dinero(a.Facturado), 340), (ReporteGraficos.Variacion(m.Facturado, a.Facturado), 450));
            Fila(("Cobrado", 40), (Dinero(m.Cobrado), 250), (Dinero(a.Cobrado), 340), (ReporteGraficos.Variacion(m.Cobrado, a.Cobrado), 450));
            Linea("Los estados reflejan la situación actual, no una reconstrucción histórica.");
        }
        g?.Dispose();
        using var stream = new MemoryStream(); doc.Save(stream, false); return stream.ToArray();
    }

    private static XBrush Pincel(string hex) =>
        new XSolidBrush(XColor.FromArgb(Convert.ToInt32(hex[1..3], 16), Convert.ToInt32(hex[3..5], 16), Convert.ToInt32(hex[5..7], 16)));

    /// Comprobante de una orden de compra, encabezado con los datos del negocio.
    public static byte[] OrdenCompra(OrdenCompra orden, ConfiguracionNegocio negocio)
    {
        var ar = CultureInfo.GetCultureInfo("es-AR");
        using var doc = new PdfDocument();
        doc.Info.Title = $"Orden de compra {orden.Numero}";
        var page = doc.AddPage(); page.Size = PdfSharp.PageSize.A4;
        using var g = XGraphics.FromPdfPage(page);
        var normal = new XFont("Arial", 11);
        var chica = new XFont("Arial", 9);
        var titulo = new XFont("Arial", 20, XFontStyleEx.Bold);
        var negrita = new XFont("Arial", 12, XFontStyleEx.Bold);
        double y = 50;

        // Cabecera con los datos configurables del taller.
        g.DrawString(negocio.Nombre, titulo, XBrushes.Black, new XPoint(40, y));
        g.DrawString(orden.TipoDocumento.ToString().ToUpper(), negrita, XBrushes.Black, new XPoint(420, y));
        y += 20;
        if (!string.IsNullOrWhiteSpace(negocio.Cuit))
        { g.DrawString($"CUIT: {negocio.Cuit}", chica, XBrushes.Black, new XPoint(40, y)); }
        g.DrawString($"N° {orden.Numero}", negrita, XBrushes.Black, new XPoint(420, y));
        y += 14;
        if (!string.IsNullOrWhiteSpace(negocio.Direccion))
        { g.DrawString($"Dirección: {negocio.Direccion}", chica, XBrushes.Black, new XPoint(40, y)); y += 14; }
        if (!string.IsNullOrWhiteSpace(negocio.Telefono) || !string.IsNullOrWhiteSpace(negocio.Email))
        { g.DrawString($"{negocio.Telefono} {negocio.Email}".Trim(), chica, XBrushes.Black, new XPoint(40, y)); y += 14; }

        y += 10;
        g.DrawLine(XPens.Black, 40, y, 555, y); y += 20;

        g.DrawString($"Fecha: {orden.Fecha:dd/MM/yyyy}", normal, XBrushes.Black, new XPoint(40, y)); y += 18;
        g.DrawString($"Proveedor: {orden.Proveedor?.Nombre} {orden.Proveedor?.Apellido}".TrimEnd(), normal, XBrushes.Black, new XPoint(40, y)); y += 18;
        g.DrawString($"Estado: {orden.Estado}", normal, XBrushes.Black, new XPoint(40, y)); y += 26;

        g.DrawString("Repuesto", negrita, XBrushes.Black, new XPoint(40, y));
        g.DrawString("Cant.", negrita, XBrushes.Black, new XPoint(330, y));
        g.DrawString("P. compra", negrita, XBrushes.Black, new XPoint(390, y));
        g.DrawString("Subtotal", negrita, XBrushes.Black, new XPoint(480, y));
        y += 6; g.DrawLine(XPens.Gray, 40, y, 555, y); y += 16;

        foreach (var i in orden.Items)
        {
            g.DrawString(i.Repuesto?.Nombre ?? $"#{i.RepuestoId}", normal, XBrushes.Black, new XPoint(40, y));
            g.DrawString(i.Cantidad.ToString(), normal, XBrushes.Black, new XPoint(330, y));
            g.DrawString(i.PrecioCompra.ToString("N2", ar), normal, XBrushes.Black, new XPoint(390, y));
            g.DrawString((i.Cantidad * i.PrecioCompra).ToString("N2", ar), normal, XBrushes.Black, new XPoint(480, y));
            y += 20;
        }

        y += 6; g.DrawLine(XPens.Black, 40, y, 555, y); y += 20;
        g.DrawString("Monto total", negrita, XBrushes.Black, new XPoint(330, y));
        g.DrawString(orden.Total.ToString("N2", ar), negrita, XBrushes.Black, new XPoint(480, y));

        using var stream = new MemoryStream(); doc.Save(stream, false); return stream.ToArray();
    }
}
