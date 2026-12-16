using System.ComponentModel.DataAnnotations;

namespace MecaniCar360.Models
{
    /// <summary>
    /// Excepción individual de autorización: sólo se almacenan las desviaciones respecto de lo heredado por los roles.
    /// La ausencia de fila equivale a "Heredar". Un único efecto por (persona, patente).
    /// </summary>
    public class PersonaPatente
    {
        public int PersonaId { get; set; }
        public Persona Persona { get; set; } = null!;

        public int PatenteId { get; set; }
        public Patente Patente { get; set; } = null!;

        public EfectoPatente Efecto { get; set; }

        /// <summary>Motivo normalizado (recorte, NFC, espacios colapsados), 10-250 caracteres. Integra el DVH.</summary>
        [Required, MaxLength(250)]
        public string Motivo { get; set; } = string.Empty;

        public DateTime FechaUtc { get; set; } = DateTime.UtcNow;

        /// <summary>Administrador responsable del último cambio.</summary>
        public int OtorgadoPorUsuarioId { get; set; }
        public Usuario OtorgadoPorUsuario { get; set; } = null!;
    }
}
