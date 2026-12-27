using System.Globalization;
using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
namespace MecaniCar360.Services;

/// Factura y presupuesto en una hoja A4 con los datos y el logo del taller.
public static class ComprobantePdf
{
    static ComprobantePdf() { GlobalFontSettings.UseWindowsFontsUnderWindows = true; }

    private sealed record Renglon(string Descripcion, int Cantidad, decimal Precio);

    public static byte[] Factura(Factura f, ConfiguracionNegocio negocio)
    {
        var ingreso = f.OrdenTrabajo.IngresoVehiculo;
        var pagado = f.Pagos.Where(p => p.Estado == EstadoPago.Pagado).Sum(p => p.Monto);
        var totales = new List<(string, string, bool)> { ("Subtotal", Dinero(f.Subtotal), false) };
        if (f.MontoDescuento > 0) totales.Add(("Descuento", "-" + Dinero(f.MontoDescuento), false));
        totales.Add(("Total", Dinero(f.Total), true));
        if (f.Estado != EstadoFactura.Anulada) { totales.Add(("Pagado", Dinero(pagado), false)); totales.Add(("Saldo", Dinero(f.Total - pagado), false)); }
        return Generar(negocio, "Factura", f.Estado == EstadoFactura.Anulada ? "ANULADA" : null,
        [
            ("Número", f.NumeroFactura), ("Fecha", f.FechaEmision.ToString("dd/MM/yyyy HH:mm")), ("Orden de trabajo", "#" + f.OrdenTrabajoId),
            ("Cliente", ingreso.ClienteNombreSnapshot), ("Vehículo", $"{ingreso.VehiculoPatenteSnapshot} · {ingreso.VehiculoDescripcionSnapshot}")
        ], f.Items.Select(i => new Renglon(i.Descripcion, i.Cantidad, i.PrecioUnitario)), totales,
        "Comprobante interno del taller. No válido como factura fiscal.");
    }

    public static byte[] Presupuesto(PresupuestoVersion v, ConfiguracionNegocio negocio)
    {
        var orden = v.Presupuesto.OrdenTrabajo; var ingreso = orden.IngresoVehiculo;
        return Generar(negocio, $"Presupuesto — versión {v.NumeroVersion}", null,
        [
            ("Orden de trabajo", "#" + orden.Id), ("Enviado", v.FechaEnvio.ToString("dd/MM/yyyy HH:mm")), ("Estado", v.Decision.ToString()),
            ("Cliente", ingreso.ClienteNombreSnapshot), ("Vehículo", $"{ingreso.VehiculoPatenteSnapshot} · {ingreso.VehiculoDescripcionSnapshot}")
        ], v.Items.Select(i => new Renglon(i.Descripcion, i.Cantidad, i.PrecioUnitario)), [("Total", Dinero(v.Total), true)],
        "Los trabajos adicionales se presupuestan aparte y requieren su aprobación.");
    }

    private static string Dinero(decimal v) => "$ " + v.ToString("N2", CultureInfo.GetCultureInfo("es-AR"));

    private static byte[] Generar(ConfiguracionNegocio negocio, string titulo, string? marca, IReadOnlyList<(string, string)> datos,
        IEnumerable<Renglon> renglones, IReadOnlyList<(string Nombre, string Valor, bool Destacado)> totales, string pie)
    {
        const double izquierda = 45, derecha = 550, fondo = 770;
        using var doc = new PdfDocument();
        doc.Info.Title = $"{negocio.Nombre} - {titulo}";
        var normal = new XFont("Arial", 10); var chica = new XFont("Arial", 8.5); var negrita = new XFont("Arial", 10, XFontStyleEx.Bold);
        var grande = new XFont("Arial", 16, XFontStyleEx.Bold); var gris = new XSolidBrush(XColor.FromArgb(90, 100, 115));
        var linea = new XPen(XColor.FromArgb(200, 206, 216), 0.8);
        XGraphics g = null!; double y = 0;
        void Pagina() { g?.Dispose(); var p = doc.AddPage(); p.Size = PdfSharp.PageSize.A4; g = XGraphics.FromPdfPage(p); y = 50; }
        void Texto(string t, XFont f, double x, XBrush? b = null) => g.DrawString(t, f, b ?? XBrushes.Black, new XPoint(x, y));
        void Derecha(string t, XFont f, double x) => g.DrawString(t, f, XBrushes.Black, new XPoint(x - g.MeasureString(t, f).Width, y));
        void Encabezado()
        {
            Texto("Concepto", negrita, izquierda); Derecha("Cant.", negrita, 350); Derecha("Precio", negrita, 450); Derecha("Subtotal", negrita, derecha);
            y += 7; g.DrawLine(linea, izquierda, y, derecha, y); y += 15;
        }
        Pagina();
        var x0 = izquierda;
        if (negocio.Logo is { Length: > 0 })
            try
            {
                using var imagen = XImage.FromStream(new MemoryStream(negocio.Logo));
                var escala = Math.Min(90d / imagen.PixelWidth, 60d / imagen.PixelHeight);
                g.DrawImage(imagen, izquierda, 38, imagen.PixelWidth * escala, imagen.PixelHeight * escala);
                x0 += imagen.PixelWidth * escala + 14;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { /* Un logo en un formato no admitido no impide entregar el comprobante. */ }
        y = 54; Texto(negocio.Nombre, grande, x0);
        foreach (var dato in new[] { string.IsNullOrWhiteSpace(negocio.Cuit) ? null : "CUIT " + negocio.Cuit, negocio.Direccion,
                     string.Join(" · ", new[] { negocio.Telefono, negocio.Email }.Where(t => !string.IsNullOrWhiteSpace(t))) }.Where(t => !string.IsNullOrWhiteSpace(t)))
        { y += 13; Texto(dato!, chica, x0, gris); }
        y = Math.Max(y, 100) + 14; g.DrawLine(linea, izquierda, y, derecha, y); y += 26;
        Texto(titulo, grande, izquierda);
        if (marca != null) g.DrawString(marca, grande, XBrushes.Firebrick, new XPoint(derecha - g.MeasureString(marca, grande).Width, y));
        y += 22;
        foreach (var (nombre, valor) in datos)
        {
            Texto(nombre + ":", negrita, izquierda);
            foreach (var parte in Partir(valor, 390, t => g.MeasureString(t, normal).Width)) { Texto(parte, normal, 150); y += 15; }
        }
        y += 14; Encabezado();
        foreach (var r in renglones)
        {
            var partes = Partir(r.Descripcion, 255, t => g.MeasureString(t, normal).Width);
            if (y + partes.Count * 14 > fondo) { Pagina(); Encabezado(); }
            Derecha(r.Cantidad.ToString(), normal, 350); Derecha(Dinero(r.Precio), normal, 450); Derecha(Dinero(r.Cantidad * r.Precio), normal, derecha);
            foreach (var parte in partes) { Texto(parte, normal, izquierda); y += 14; }
            y += 4;
        }
        if (y + totales.Count * 18 + 40 > fondo) Pagina();
        g.DrawLine(linea, izquierda, y - 4, derecha, y - 4); y += 14;
        foreach (var t in totales) { var f = t.Destacado ? new XFont("Arial", 13, XFontStyleEx.Bold) : normal; Derecha(t.Nombre, f, 430); Derecha(t.Valor, f, derecha); y += 18; }
        y = 800; Texto(pie, chica, izquierda, gris);
        g.Dispose();
        using var salida = new MemoryStream(); doc.Save(salida, false); return salida.ToArray();
    }

    /// Divide un texto en renglones que entren en el ancho; una palabra más larga que el renglón se corta.
    public static List<string> Partir(string texto, double ancho, Func<string, double> medir)
    {
        var lineas = new List<string>(); var actual = "";
        foreach (var palabra in (texto ?? "").Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            var resto = palabra;
            var prueba = actual.Length == 0 ? resto : actual + " " + resto;
            if (medir(prueba) <= ancho) { actual = prueba; continue; }
            if (actual.Length > 0) { lineas.Add(actual); actual = ""; }
            while (medir(resto) > ancho && resto.Length > 1)
            {
                var n = resto.Length - 1;
                while (n > 1 && medir(resto[..n]) > ancho) n--;
                lineas.Add(resto[..n]); resto = resto[n..];
            }
            actual = resto;
        }
        if (actual.Length > 0 || lineas.Count == 0) lineas.Add(actual);
        return lineas;
    }
}
