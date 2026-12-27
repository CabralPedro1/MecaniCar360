using Microsoft.EntityFrameworkCore;
namespace MecaniCar360.Models.ViewModels;

/// Datos para dibujar el paginador, sin depender del tipo de los elementos.
public interface IPagina { int Numero { get; } int Paginas { get; } int Total { get; } string? Busqueda { get; } string? Filtro { get; } }

/// Una página de una lista resuelta en la base: sólo se traen las filas que se muestran.
public sealed record Pagina<T>(IReadOnlyList<T> Items, int Numero, int Total, string? Busqueda = null, string? Filtro = null) : IPagina
{
    public const int Tamano = 25;
    public static readonly Pagina<T> Vacia = new([], 1, 0);
    public int Paginas => Math.Max(1, (int)Math.Ceiling(Total / (double)Tamano));

    /// La consulta debe venir ordenada. Una página fuera de rango muestra la última.
    public static async Task<Pagina<T>> CrearAsync(IQueryable<T> consulta, int numero, string? busqueda = null, string? filtro = null)
    {
        var total = await consulta.CountAsync();
        var actual = Ajustar(numero, total);
        return new(await consulta.Skip((actual - 1) * Tamano).Take(Tamano).ToListAsync(), actual, total, busqueda, filtro);
    }

    public static int Ajustar(int numero, int total) => Math.Clamp(numero, 1, Math.Max(1, (int)Math.Ceiling(total / (double)Tamano)));
    /// Palabras a buscar: todas deben aparecer. Se acota para no armar consultas enormes.
    public static string[] Palabras(string? busqueda) =>
        (busqueda ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p => p.Length > 50 ? p[..50] : p).Take(5).ToArray();
}
