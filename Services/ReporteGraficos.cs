using System.Globalization;
using MecaniCar360.Models.ViewModels;

namespace MecaniCar360.Services;

/// Cálculos compartidos por la vista web y el PDF para los gráficos de torta: porciones, colores y trazado SVG.
public static class ReporteGraficos
{
    // Colores diferenciables entre sí; el valor y la etiqueta siempre se muestran también como texto.
    public static readonly string[] Paleta =
        { "#006e65", "#e09f3e", "#3a6ea5", "#b5493b", "#7a5ea8", "#5cc2a8", "#8a6d3b", "#8b9aa8", "#d47fa6", "#2b3f55" };

    /// Porciones con valor mayor que cero. Sin datos devuelve una lista vacía.
    public static List<ReportePorcion> Porciones(IEnumerable<(string Etiqueta, int Valor)> datos)
    {
        var validos = datos.Where(d => d.Valor > 0).ToList();
        var total = validos.Sum(d => (long)d.Valor);
        return validos.Select((d, i) => new ReportePorcion(d.Etiqueta, d.Valor, Paleta[i % Paleta.Length], 100.0 * d.Valor / total)).ToList();
    }

    /// Conserva las primeras <paramref name="principales"/> categorías y agrupa el resto en «Otros».
    public static List<(string Etiqueta, int Valor)> ConOtros(IEnumerable<(string Etiqueta, int Valor)> ordenadas, int principales)
    {
        var lista = ordenadas.ToList();
        if (lista.Count <= principales) return lista;
        var resultado = lista.Take(principales).ToList();
        var resto = lista.Skip(principales).Sum(d => d.Valor);
        if (resto > 0) resultado.Add(("Otros", resto));
        return resultado;
    }

    /// Ángulo inicial y barrido (en grados, sentido horario, empezando arriba) de cada porción.
    public static IEnumerable<(ReportePorcion Porcion, double Inicio, double Barrido)> Sectores(IReadOnlyList<ReportePorcion> porciones)
    {
        var inicio = -90.0;
        foreach (var p in porciones)
        {
            var barrido = 360.0 * p.Porcentaje / 100.0;
            yield return (p, inicio, barrido);
            inicio += barrido;
        }
    }

    /// Trazado de un sector circular para SVG. Un sector de 360° se dibuja con un círculo aparte.
    public static string RutaSvg(double cx, double cy, double radio, double inicio, double barrido)
    {
        string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        var a1 = inicio * Math.PI / 180.0;
        var a2 = (inicio + barrido) * Math.PI / 180.0;
        var x1 = cx + radio * Math.Cos(a1); var y1 = cy + radio * Math.Sin(a1);
        var x2 = cx + radio * Math.Cos(a2); var y2 = cy + radio * Math.Sin(a2);
        var grande = barrido > 180.0 ? 1 : 0;
        return $"M {N(cx)} {N(cy)} L {N(x1)} {N(y1)} A {N(radio)} {N(radio)} 0 {grande} 1 {N(x2)} {N(y2)} Z";
    }

    /// Texto de variación porcentual frente al período anterior; sin base de comparación no se calcula.
    public static string Variacion(decimal actual, decimal anterior) =>
        anterior == 0 ? "—" : ((actual - anterior) / anterior * 100m).ToString("+0.0;-0.0;0.0", CultureInfo.GetCultureInfo("es-AR")) + "%";
}
