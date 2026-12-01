using MecaniCar360.Models.Enums;

namespace MecaniCar360.Models
{
    public class Pago
    {
        public int Id { get; set; }

        public int FacturaId { get; set; }
        public Factura Factura { get; set; } = null!;

        public decimal Monto { get; set; }

        /// Importe con el que abona el cliente.
        /// Nulo en los pagos anteriores a esta versión: no se registraba con cuánto se abonaba.
        public decimal? PagaCon { get; set; }

        /// Vuelto a entregar (PagaCon - Monto), nunca negativo.
        public decimal? Cambio { get; set; }
        public DateTime FechaPago { get; set; }  

        public MetodoPago MetodoPago { get; set; }
        public EstadoPago Estado { get; set; } = EstadoPago.Pendiente;

        public int RegistradoPorUsuarioId { get; set; }
        public Usuario RegistradoPorUsuario { get; set; } = null!;
    }


}
