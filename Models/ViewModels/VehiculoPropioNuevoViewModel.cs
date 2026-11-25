using System.ComponentModel.DataAnnotations;
using MecaniCar360.Models;

namespace MecaniCar360.Models.ViewModels;

public sealed class VehiculoPropioNuevoViewModel : IValidatableObject
{
    [Required, MaxLength(10)] public string Patente { get; set; } = "";
    [MaxLength(17)] public string? Vin { get; set; }
    public int? MarcaId { get; set; }
    public int? ModeloId { get; set; }
    [MaxLength(100)] public string? MarcaManual { get; set; }
    [MaxLength(100)] public string? ModeloManual { get; set; }
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (!MecaniCar360.Helpers.ReferenciaVehiculo.EsValida(MarcaId, ModeloId, MarcaManual, ModeloManual))
            yield return new ValidationResult("Seleccione marca y modelo, o indique las referencias manuales.", new[] { nameof(MarcaId), nameof(ModeloId) });
    }
    [Range(1900, 2100)] public int Anio { get; set; } = DateTime.Today.Year;
    [MaxLength(50)] public string? Color { get; set; }
    [Range(0, int.MaxValue)] public int? Kilometraje { get; set; }
}
