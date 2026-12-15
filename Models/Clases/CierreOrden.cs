using MecaniCar360.Models.Enums;

namespace MecaniCar360.Models
{
    /// <summary>
    /// Cierre anticipado de una orden (sin reparación o con reparación cancelada). Una orden tiene a lo sumo uno.
    /// Sólo guarda lo que no consta en otra entidad: motivo, responsable, estados y las cantidades facturables
    /// declaradas. Diagnóstico, versiones, movimientos de stock e historial de estados se conservan intactos.
    /// </summary>
    public class CierreOrden
    {
        public int Id { get; set; }

        public int OrdenTrabajoId { get; set; }
        public OrdenTrabajo OrdenTrabajo { get; set; } = null!;

        public EstadoOrden EstadoAnterior { get; set; }
        public EstadoOrden EstadoResultante { get; set; }
        public ResultadoCierreOrden Resultado { get; set; }
        public MotivoCierreOrden Motivo { get; set; }

        public string Detalle { get; set; } = string.Empty;

        public int UsuarioId { get; set; }
        public Usuario Usuario { get; set; } = null!;

        public DateTime Fecha { get; set; }

        /// Trabajos (ítems sin repuesto) de la última versión aprobada y cantidad efectivamente realizada.
        public List<CierreOrdenItem> Items { get; set; } = new();

        /// Material comprometido en la orden: cuánto se utilizó (facturable) y cuánto volvió al inventario.
        public List<CierreOrdenMaterial> Materiales { get; set; } = new();
    }

    public class CierreOrdenItem
    {
        public int Id { get; set; }

        public int CierreOrdenId { get; set; }
        public CierreOrden CierreOrden { get; set; } = null!;

        public int PresupuestoVersionItemId { get; set; }
        public PresupuestoVersionItem PresupuestoVersionItem { get; set; } = null!;

        public int CantidadRealizada { get; set; }
    }

    public class CierreOrdenMaterial
    {
        public int Id { get; set; }

        public int CierreOrdenId { get; set; }
        public CierreOrden CierreOrden { get; set; } = null!;

        public int RepuestoId { get; set; }
        public Repuesto Repuesto { get; set; } = null!;

        /// Neto comprometido en la orden al cerrar (egresos menos reintegros previos).
        public int CantidadComprometida { get; set; }

        /// Utilizada y no recuperable: es la cantidad facturable.
        public int CantidadUtilizada { get; set; }

        /// Devuelta al inventario por este cierre (movimiento ReintegroOrdenTrabajo).
        public int CantidadReintegrada { get; set; }
    }
}
