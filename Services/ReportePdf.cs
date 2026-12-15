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
        g?.Dispose();
        using var stream = new MemoryStream(); doc.Save(stream, false); return stream.ToArray();
    }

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
