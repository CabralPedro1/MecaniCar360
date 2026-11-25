using Microsoft.AspNetCore.Mvc.Rendering;
namespace MecaniCar360.Models.ViewModels;
public sealed record CompatibilidadModelo(int ModeloId, string Nombre);
public sealed record CompatibilidadesRepuestoViewModel(int RepuestoId, string Nombre,
    IReadOnlyList<CompatibilidadModelo> Compatibilidades, IReadOnlyList<SelectListItem> Modelos);
