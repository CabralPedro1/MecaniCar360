using System.Globalization;
using System.Text;
using MecaniCar360.Models.ViewModels;

namespace MecaniCar360.Services;

/// Exportación del reporte en texto separado por punto y coma (apertura directa en Excel en configuración regional es-AR).
public static class ReporteCsv
{
    public static byte[] Generar(ReportesViewModel m, DateTime generado)
    {
        var ar = CultureInfo.GetCultureInfo("es-AR");
        var sb = new StringBuilder();
        string Dec(decimal v) => v.ToString("0.00", ar);
        // Los números/porcentajes generados por el reporte no son textos libres y deben conservar el tipo al abrir el CSV.
        void Fila(params object?[] celdas) => sb.Append(string.Join(';', celdas.Select(c => c switch {
            null => "", decimal d => Escapar(Dec(d)), VariacionGenerada v => Escapar(v.Texto),
            IFormattable f => Escapar(f.ToString(null, ar) ?? ""), _ => Celda(c.ToString() ?? "") }))).Append("\r\n");
        VariacionGenerada Variacion(decimal actual, decimal anterior) => new(ReporteGraficos.Variacion(actual, anterior));

        Fila("MecaniCar360 - Rendimiento del taller");
        Fila("Período", $"{m.Filtro.Desde:dd/MM/yyyy} a {m.Filtro.Hasta:dd/MM/yyyy}");
        Fila("Generado", generado.ToString("dd/MM/yyyy HH:mm"));
        Fila();
        Fila("Indicador", "Valor");
        Fila("Órdenes ingresadas", m.Ingresadas); Fila("Con finalización registrada", m.Finalizadas); Fila("Entregadas", m.Entregadas);
        Fila("En reparación", m.EnReparacion); Fila("Rechazadas", m.Rechazadas); Fila("Facturas emitidas", m.Facturas);
        Fila("Facturado", m.Facturado); Fila("Cobrado", m.Cobrado); Fila("Saldo", m.Saldo);
        Fila("Promedio de reparación (días)", m.PromedioReparacionDias == null ? null : Math.Round(m.PromedioReparacionDias.Value, 1));
        Fila();
        Fila("Estado", "Cantidad"); foreach (var e in m.Estados) Fila(e.Estado.ToString(), e.Cantidad);
        Fila(); Fila("Concepto", "Unidades", "Importe aprobado", "Porcentaje");
        foreach (var c in m.Conceptos) Fila(c.Descripcion, c.Cantidad, c.Importe, Math.Round(c.Porcentaje, 1));
        Fila(); Fila("Mes", "Órdenes ingresadas", "Facturado");
        foreach (var x in m.Meses) Fila(x.Mes.ToString("yyyy-MM"), x.Ordenes, x.Facturado);
        Fila(); Fila("Mecánico", "Órdenes", "Facturas", "Facturado");
        foreach (var x in m.Mecanicos) Fila(x.Nombre, x.Ordenes, x.Facturas, x.Facturado);
        Fila(); Fila("Repuesto más usado", "Consumo registrado (sin diagnóstico)");
        foreach (var x in m.RepuestosUsados) Fila(x.Nombre, x.Cantidad);
        Fila(); Fila("Stock crítico", "Stock actual", "Stock mínimo");
        foreach (var x in m.StockCritico) Fila(x.Nombre, x.Stock, x.Minimo);
        Fila(); Fila("Turnos por estado", "Cantidad");
        foreach (var x in m.Turnos) Fila(x.Estado.ToString(), x.Cantidad);
        if (m.Anterior != null)
        {
            var a = m.Anterior;
            Fila(); Fila("Comparación", "Actual", $"Anterior {a.Desde:dd/MM/yyyy} a {a.Hasta:dd/MM/yyyy}", "Variación");
            Fila("Órdenes ingresadas", m.Ingresadas, a.Ingresadas, Variacion(m.Ingresadas, a.Ingresadas));
            Fila("Órdenes entregadas", m.Entregadas, a.Entregadas, Variacion(m.Entregadas, a.Entregadas));
            Fila("Facturas emitidas", m.Facturas, a.Facturas, Variacion(m.Facturas, a.Facturas));
            Fila("Facturado", m.Facturado, a.Facturado, Variacion(m.Facturado, a.Facturado));
            Fila("Cobrado", m.Cobrado, a.Cobrado, Variacion(m.Cobrado, a.Cobrado));
        }
        // BOM UTF-8 para que Excel respete las tildes.
        return new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    private sealed record VariacionGenerada(string Texto);

    private static bool InicioRiesgoso(string texto)
    {
        var inicio = 0;
        while (inicio < texto.Length && (char.IsWhiteSpace(texto[inicio]) || char.IsControl(texto[inicio])))
        {
            if (char.IsControl(texto[inicio])) return true;
            inicio++;
        }
        return inicio < texto.Length && "=+-@＝＋－＠".Contains(texto[inicio]);
    }

    /// Prefijo de texto para las celdas de Excel (ClosedXML almacena strings como texto).
    internal static string Neutralizar(string texto) => InicioRiesgoso(texto) ? "'" + texto : texto;

    private static string Escapar(string texto, bool forzar = false) =>
        forzar || texto.IndexOfAny(new[] { ';', '"', '\r', '\n', '\t' }) >= 0
            ? "\"" + texto.Replace("\"", "\"\"") + "\"" : texto;

    /// Para apertura directa en Excel: texto riesgoso con tabulador dentro de un campo entre comillas.
    /// La mitigación depende del lector de CSV; no debe interpretarse como garantía al reexportar el archivo.
    public static string Celda(string texto) =>
        InicioRiesgoso(texto) ? Escapar("\t" + texto, forzar: true) : Escapar(texto);
}
