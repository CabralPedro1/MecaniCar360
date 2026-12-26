using System.ComponentModel.DataAnnotations;

namespace MecaniCar360.Models.ViewModels;

public sealed class ServicioEdicionViewModel
{
    public int Id { get; set; }

    [Required, StringLength(120)]
    public string Nombre { get; set; } = "";

    [StringLength(300), Display(Name = "Descripción")]
    public string? Descripcion { get; set; }

    [Required]
    public decimal? Precio { get; set; }
}

/// Desplegable de servicios del alta de turnos (portal y mostrador).
public sealed record SelectorServicioViewModel(IReadOnlyList<Servicio> Servicios, int? Seleccionado, bool Obligatorio);
