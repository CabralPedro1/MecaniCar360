using MecaniCar360.Models.Enums;
namespace MecaniCar360.Models.ViewModels;

public sealed record TotalMedio(MetodoPago Medio, decimal Cobrado, decimal Devuelto) { public decimal Neto => Cobrado - Devuelto; }

public sealed class CajaViewModel
{
    public DateTime Desde { get; init; }
    public IReadOnlyList<TotalMedio> Medios { get; init; } = [];
    public int CantidadPagos { get; init; }
    public decimal FondoSugerido { get; init; }
    public Pagina<CierreCaja> Cierres { get; init; } = Pagina<CierreCaja>.Vacia;
    public decimal Neto(MetodoPago medio) => Medios.FirstOrDefault(m => m.Medio == medio)?.Neto ?? 0m;
    public decimal Total => Medios.Sum(m => m.Neto);
}
