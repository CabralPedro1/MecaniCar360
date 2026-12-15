using MecaniCar360.Models.Enums;
using System.ComponentModel.DataAnnotations;

namespace MecaniCar360.Models
{
    public class OrdenTrabajo
    {
        public int Id { get; set; }

        // =====================================
        // INGRESO DEL VEHICULO
        // =====================================

        public int IngresoVehiculoId { get; set; }
        public IngresoVehiculo IngresoVehiculo { get; set; } = null!;

        // =====================================
        // MECÁNICO
        // =====================================

        public int? MecanicoId { get; set; }
        public Persona? Mecanico { get; set; }

        // =====================================
        // ESTADO
        // =====================================

        public EstadoOrden EstadoActual { get; set; } = EstadoOrden.Pendiente;

        // Estado concreto (patrón State) derivado del valor persistido; no se mapea a la base.
        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public MecaniCar360.Patterns.State.IEstadoOrden Estado => MecaniCar360.Patterns.State.EstadosOrden.Para(EstadoActual);

        // =====================================
        // TIEMPOS
        // =====================================

        public DateTime FechaInicio { get; set; }

        public DateTime? FechaFin { get; set; }

        public int? HorasEstimadas { get; set; }

        [Range(0, 1000)]
        public int? HorasReales { get; set; }

        // =====================================
        // USUARIO
        // =====================================

        public int CreadaPorUsuarioId { get; set; }
        public Usuario CreadaPorUsuario { get; set; } = null!;

        // =====================================
        // DIAGNÓSTICOS
        // =====================================

        public Diagnostico? Diagnostico { get; set; }

        public decimal? CostoDiagnostico { get; set; }

        // =====================================
        // PRESUPUESTO
        // =====================================

        public Presupuesto? Presupuesto { get; set; }

        // =====================================
        // HISTORIAL
        // =====================================

        public List<OrdenTrabajoEstadoHistorial> HistorialEstados { get; set; } = new();

        // =====================================
        // INFORMACIÓN ADICIONAL
        // =====================================

        public string? Observaciones { get; set; }


        // =====================================
        // RESULTADOS
        // =====================================

        public CalificacionTrabajo? Calificacion { get; set; }

        public Factura? Factura { get; set; }

        /// Registro de cierre sin reparación o de cancelación de la reparación; ausente en el circuito normal.
        public CierreOrden? Cierre { get; set; }

        public Garantia? Garantia { get; set; }

        public List<EvidenciaTrabajo> Evidencias { get; set; } = new();
    }



    public class OrdenTrabajoEstadoHistorial
    {
        public int Id { get; set; }

        public int OrdenTrabajoId { get; set; }
        public OrdenTrabajo OrdenTrabajo { get; set; } = null!;

        public EstadoOrden Estado { get; set; }

        public DateTime Fecha { get; set; }

        public int? MecanicoId { get; set; }
        public Persona? Mecanico { get; set; }
    }
}
