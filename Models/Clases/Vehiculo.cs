using System.ComponentModel.DataAnnotations;

namespace MecaniCar360.Models
{
    public class Vehiculo : IValidatableObject
    {
        public int Id { get; set; }

        [Required]
        [StringLength(10)]
        public string Patente { get; set; } = string.Empty;

        [StringLength(17)]
        public string? Vin { get; set; }

        // Marca
        public int? MarcaId { get; set; }
        public Marca? Marca { get; set; }

        // Modelo
        public int? ModeloId { get; set; }
        public Modelo? Modelo { get; set; }

        [StringLength(100)]
        public string? MarcaManual { get; set; }
        [StringLength(100)]
        public string? ModeloManual { get; set; }
        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public string MarcaVisible => MarcaId.HasValue ? Marca?.Nombre ?? "" : MarcaManual ?? "";
        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public string ModeloVisible => ModeloId.HasValue ? Modelo?.Nombre ?? "" : ModeloManual ?? "";

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (!MecaniCar360.Helpers.ReferenciaVehiculo.EsValida(MarcaId, ModeloId, MarcaManual, ModeloManual))
                yield return new ValidationResult("Seleccione marca y modelo del catálogo, marca del catálogo y otro modelo, o indique otra marca y otro modelo.", new[] { nameof(MarcaId), nameof(ModeloId), nameof(MarcaManual), nameof(ModeloManual) });
        }

        [Range(1900, 2100)]
        public int Anio { get; set; }

        [StringLength(50)]
        public string? Color { get; set; }

        [StringLength(50)]
        public string? Motor { get; set; }

        [StringLength(50)]
        public string? Version { get; set; }

        public int? Kilometraje { get; set; }

        public DateTime FechaCreacion { get; set; } = DateTime.Now;

        public bool Activo { get; set; } = true;

        // Navegación
        public List<DominioVehicular> DominiosVehiculares { get; set; } = new();

        public List<Turno> Turnos { get; set; } = new();

        public List<IngresoVehiculo> IngresosVehiculo { get; set; } = new();
    }
}