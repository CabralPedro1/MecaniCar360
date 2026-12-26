using MecaniCar360.Models.Enums;
using System.ComponentModel.DataAnnotations;

namespace MecaniCar360.Models.ViewModels
{
    public class CrearTurnoViewModel
    {
        // =====================================
        // CLIENTE
        // =====================================

        [Required]
        public int ClienteId { get; set; }


        // =====================================
        // VEHÍCULO
        // =====================================

        [Range(1, int.MaxValue)]
        public int? VehiculoId { get; set; }


        // =====================================
        // TIPO DE TURNO
        // =====================================

        [Required]
        public TipoTurno Tipo { get; set; }

        [Range(1, int.MaxValue)]
        [Display(Name = "Servicio")]
        public int? ServicioId { get; set; }


        // =====================================
        // FECHA Y HORARIO
        // =====================================

        [Display(Name = "Fecha y hora")]
        public DateTime? FechaInicio { get; set; }


        // =====================================
        // MOTIVO
        // =====================================

        [Required]
        [StringLength(500)]
        [Display(Name = "Motivo")]
        public string Motivo { get; set; } = string.Empty;


        // =====================================
        // OBSERVACIONES
        // =====================================

        [StringLength(1000)]
        [Display(Name = "Observaciones")]
        public string? Observaciones { get; set; }


        // =====================================
        // DATOS PARA LA VISTA
        // =====================================

        public bool AtencionInmediata { get; set; }

        public string? NombreCliente { get; set; }

        public string? VehiculoDescripcion { get; set; }
    }
}