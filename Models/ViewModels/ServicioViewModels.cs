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

/// Desplegable de servicios del alta de turnos. En el portal, confirmar equivale a aceptar el precio.
public sealed record SelectorServicioViewModel(IReadOnlyList<Servicio> Servicios, int? Seleccionado, bool AceptaAlConfirmar);
