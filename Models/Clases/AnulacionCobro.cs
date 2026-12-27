using System.ComponentModel.DataAnnotations;

namespace MecaniCar360.Models
{
    /// Registro de por qué se anuló una factura o uno de sus pagos. Lo anulado no se borra: cambia de estado.
    public class AnulacionCobro
    {
        public int Id { get; set; }

        public int FacturaId { get; set; }
        public Factura Factura { get; set; } = null!;

        /// Nulo cuando se anuló la factura completa.
        public int? PagoId { get; set; }
        public Pago? Pago { get; set; }

        [Required, MaxLength(500)]
        public string Motivo { get; set; } = string.Empty;

        public DateTime Fecha { get; set; }

        public int UsuarioId { get; set; }
        public Usuario Usuario { get; set; } = null!;
    }
}
