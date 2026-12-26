using System.Globalization;
using ClosedXML.Excel;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
namespace MecaniCar360.Services;

/// Exportación de la consulta de auditoría (Excel y PDF). Reutiliza ClosedXML y PDFsharp de Reportes.
public static class AuditoriaArchivos
{
    static AuditoriaArchivos() { GlobalFontSettings.UseWindowsFontsUnderWindows = true; }

    /// Neutraliza la inyección de fórmulas: un texto que empiece por = + - @, tabulación o retorno se guarda como texto literal.
    public static string Neutralizar(string? valor)
    {
        if (string.IsNullOrEmpty(valor)) return "";
        return valor[0] is '=' or '+' or '-' or '@' or '\t' or '\r' or '\n' ? "'" + valor : valor;
    }

    static string Periodo(AuditoriaExportacion e) =>
        $"{(e.Filtro.Desde?.ToString("dd/MM/yyyy") ?? "sin límite inicial")} a {(e.Filtro.Hasta?.ToString("dd/MM/yyyy") ?? "sin límite final")}";

    static string Filtros(AuditoriaExportacion e)
    {
        var f = e.Filtro;
        var p = new List<string>();
        if (!string.IsNullOrWhiteSpace(f.Modulo)) p.Add("módulo=" + f.Modulo);
        if (!string.IsNullOrWhiteSpace(f.Accion)) p.Add("operación=" + f.Accion);
        if (f.UsuarioId.HasValue) p.Add("usuario #" + f.UsuarioId);
        if (!string.IsNullOrWhiteSpace(f.Entidad)) p.Add("entidad=" + f.Entidad);
        if (f.EntidadId.HasValue) p.Add("entidad #" + f.EntidadId);
        if (!string.IsNullOrWhiteSpace(f.Resultado)) p.Add("resultado=" + f.Resultado);
        return p.Count == 0 ? "ninguno" : string.Join("; ", p);
    }

    public static byte[] Excel(AuditoriaExportacion e, DateTime generado)
    {
        using var libro = new XLWorkbook();
        var h = libro.Worksheets.Add("Eventos");
        h.Cell(1, 1).Value = "MecaniCar360 - Auditoría de operaciones"; h.Cell(1, 1).Style.Font.Bold = true; h.Cell(1, 1).Style.Font.FontSize = 14;
        h.Cell(2, 1).Value = "Período"; h.Cell(2, 2).Value = Periodo(e);
        h.Cell(3, 1).Value = "Filtros"; h.Cell(3, 2).Value = Neutralizar(Filtros(e));
        h.Cell(4, 1).Value = "Generado"; h.Cell(4, 2).Value = generado.ToString("dd/MM/yyyy HH:mm");
        h.Cell(5, 1).Value = "Eventos"; h.Cell(5, 2).Value = $"{e.Registros.Count} de {e.Resumen.Total}" + (e.Truncada ? $" (limitado a {AuditoriaExportacion.LimiteFilas})" : "");
        var cab = new[] { "Id", "Fecha/hora", "Base temporal", "Usuario", "Módulo", "Operación", "Código", "Entidad", "Id entidad", "Resultado", "Descripción", "Nombre actual de la persona" };
        for (var c = 0; c < cab.Length; c++) h.Cell(7, c + 1).Value = cab[c];
        h.Range(7, 1, 7, cab.Length).Style.Font.Bold = true; h.Range(7, 1, 7, cab.Length).Style.Fill.BackgroundColor = XLColor.LightGray;
        var f = 8;
        foreach (var r in e.Registros)
        {
            h.Cell(f, 1).Value = r.Id; h.Cell(f, 2).Value = r.FechaPresentacion.ToString("dd/MM/yyyy HH:mm:ss"); h.Cell(f, 3).Value = r.BaseFecha;
            h.Cell(f, 4).Value = Neutralizar(r.Actor ?? "Sin actor registrado"); h.Cell(f, 5).Value = r.Modulo; h.Cell(f, 6).Value = Neutralizar(r.Etiqueta);
            h.Cell(f, 7).Value = Neutralizar(r.Accion); h.Cell(f, 8).Value = Neutralizar(r.Entidad);
            if (r.EntidadId.HasValue) h.Cell(f, 9).Value = r.EntidadId.Value;
            h.Cell(f, 10).Value = r.Resultado ?? "No informado"; h.Cell(f, 11).Value = Neutralizar(r.Descripcion);
            if (r.PersonaNombreActual != null) h.Cell(f, 12).Value = Neutralizar(r.PersonaNombreActual);
            f++;
        }
        if (e.Registros.Count == 0) h.Cell(f, 1).Value = "No hay eventos para los filtros seleccionados.";
        h.Columns(1, cab.Length).AdjustToContents();
        var a = libro.Worksheets.Add("Resumen");
        a.Cell(1, 1).Value = "Indicador"; a.Cell(1, 2).Value = "Cantidad"; a.Range(1, 1, 1, 2).Style.Font.Bold = true;
        var fa = 2;
        void Grupo(string titulo, IEnumerable<AuditoriaDato> datos)
        {
            a.Cell(fa, 1).Value = titulo; a.Cell(fa, 1).Style.Font.Bold = true; fa++;
            foreach (var d in datos) { a.Cell(fa, 1).Value = Neutralizar(d.Etiqueta); a.Cell(fa, 2).Value = d.Cantidad; fa++; }
        }
        Grupo("Total de eventos", new[] { new AuditoriaDato("Eventos", e.Resumen.Total), new AuditoriaDato("Inicios de sesión", e.Resumen.LoginExitosos), new AuditoriaDato("Inicios de sesión rechazados", e.Resumen.LoginFallidos), new AuditoriaDato("Accesos denegados", e.Resumen.AccesosDenegados) });
        Grupo("Por día", e.Resumen.PorDia); Grupo("Por módulo", e.Resumen.PorModulo); Grupo("Por operación", e.Resumen.PorOperacion);
        Grupo("Por resultado", e.Resumen.PorResultado); 
        var otrosUsuarios = e.Resumen.ConUsuario - e.Resumen.PorUsuario.Sum(d => d.Cantidad);
        Grupo("Por usuario", otrosUsuarios > 0 ? e.Resumen.PorUsuario.Append(new AuditoriaDato("Otros", otrosUsuarios)) : e.Resumen.PorUsuario);
        a.Columns(1, 2).AdjustToContents();
        using var s = new MemoryStream(); libro.SaveAs(s); return s.ToArray();
    }

    public static byte[] Pdf(AuditoriaExportacion e, DateTime generado)
    {
        using var doc = new PdfDocument();
        doc.Info.Title = "MecaniCar360 - Auditoría de operaciones";
        var normal = new XFont("Arial", 9); var chica = new XFont("Arial", 8); var negrita = new XFont("Arial", 11, XFontStyleEx.Bold);
        var titulo = new XFont("Arial", 18, XFontStyleEx.Bold);
        PdfPage page = doc.AddPage(); page.Size = PdfSharp.PageSize.A4; var g = XGraphics.FromPdfPage(page); double y = 45;
        string Cortar(string? t, int n) { t ??= ""; return t.Length <= n ? t : t[..(n - 1)] + "…"; }
        void Nueva() { g.Dispose(); page = doc.AddPage(); page.Size = PdfSharp.PageSize.A4; g = XGraphics.FromPdfPage(page); y = 45; }
        void Linea(string t, XFont? f = null, double paso = 15) { if (y > 790) Nueva(); g.DrawString(t, f ?? normal, XBrushes.Black, new XPoint(40, y)); y += paso; }
        Linea("MecaniCar360", titulo, 26); Linea("Auditoría de operaciones", negrita, 18);
        Linea($"Período: {Periodo(e)}"); Linea($"Filtros: {Cortar(Filtros(e), 110)}"); Linea($"Generado: {generado:dd/MM/yyyy HH:mm}");
        Linea($"Eventos: {e.Registros.Count} de {e.Resumen.Total}" + (e.Truncada ? $" (se muestran los {AuditoriaExportacion.LimiteFilas} más recientes)" : ""), negrita, 20);
        Linea($"Inicios de sesión: {e.Resumen.LoginExitosos} | Inicios de sesión rechazados: {e.Resumen.LoginFallidos} | Accesos denegados: {e.Resumen.AccesosDenegados}", normal, 22);
        // Torta con sus referencias; las primeras cinco categorías y el resto en «Otros».
        void Torta(string t, IReadOnlyList<AuditoriaDato> datos)
        {
            var porciones = AuditoriaResumen.Porciones(datos);
            if (porciones.Count == 0) return;
            if (y > 650) Nueva(); // título, torta y referencias quedan juntos
            Linea(t, negrita, 10);
            if (porciones.Count == 1) g.DrawEllipse(Color(porciones[0].Color), 45, y, 100, 100);
            else foreach (var s in ReporteGraficos.Sectores(porciones)) g.DrawPie(Color(s.Porcion.Color), 45, y, 100, 100, s.Inicio, s.Barrido);
            var fila = y + 14;
            foreach (var p in porciones)
            {
                g.DrawRectangle(Color(p.Color), 175, fila - 8, 9, 9);
                g.DrawString($"{Cortar(p.Etiqueta, 45)}: {p.Valor} ({p.Porcentaje.ToString("N1", CultureInfo.GetCultureInfo("es-AR"))}%)", normal, XBrushes.Black, new XPoint(190, fila));
                fila += 16;
            }
            y += 128;
        }
        static XBrush Color(string hex) => new XSolidBrush(XColor.FromArgb(Convert.ToInt32(hex[1..3], 16), Convert.ToInt32(hex[3..5], 16), Convert.ToInt32(hex[5..7], 16)));
        Torta("Eventos por módulo", e.Resumen.PorModulo); Torta("Operaciones más frecuentes", e.Resumen.PorOperacion);
        Torta("Eventos por resultado", e.Resumen.PorResultado);
        if (e.Resumen.PorDia.Count > 0)
        {
            if (y > 740) Nueva();
            Linea("Eventos por día", negrita, 18);
            foreach (var d in e.Resumen.PorDia) Linea($"{d.Etiqueta}: {d.Cantidad}", chica, 13);
            y += 8;
        }
        if (y > 650) Nueva();
        Linea("Eventos", negrita, 18);
        if (e.Registros.Any(r => r.PersonaNombreActual != null))
        {
            Linea("Nombre actual: nombre vigente de la persona al generar el informe; puede diferir del que tenía al ocurrir el evento.", chica, 10);
            Linea("El identificador (Persona #N) es el dato trazable. Los nombres muy largos se abrevian con «…»; el Excel contiene el nombre completo.", chica, 14);
        }
        if (e.Registros.Count == 0) Linea("No hay eventos para los filtros seleccionados.");
        foreach (var r in e.Registros)
        {
            if (y > 800) { Nueva(); Linea("Eventos (continuación)", negrita, 18); }
            g.DrawString($"{r.FechaPresentacion:dd/MM/yy HH:mm}", chica, XBrushes.Black, new XPoint(40, y));
            g.DrawString(Cortar(r.Actor ?? "—", 14), chica, XBrushes.Black, new XPoint(105, y));
            g.DrawString(Cortar(r.Etiqueta, 34), chica, XBrushes.Black, new XPoint(185, y));
            g.DrawString(Cortar(r.EntidadId.HasValue ? $"{r.Entidad} #{r.EntidadId}" : r.Entidad, 22), chica, XBrushes.Black, new XPoint(365, y));
            g.DrawString(Cortar(r.Resultado ?? "—", 10), chica, XBrushes.Black, new XPoint(480, y)); y += 12;
            if (r.PersonaNombreActual != null) { g.DrawString(Cortar("Nombre actual: " + r.PersonaNombreActual, 40), chica, XBrushes.Gray, new XPoint(365, y - 2)); y += 9; }
        }
        g.Dispose(); using var s = new MemoryStream(); doc.Save(s, false); return s.ToArray();
    }
}
