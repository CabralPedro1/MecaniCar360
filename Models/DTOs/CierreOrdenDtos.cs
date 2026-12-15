using MecaniCar360.Models.Enums;

namespace MecaniCar360.Models.DTOs
{
    /// <summary>Trabajo (ítem sin repuesto) del alcance aprobado cuya cantidad realizada debe declararse al cerrar.</summary>
    public sealed record TrabajoCierre(int ItemId, string Descripcion, int CantidadAprobada, decimal PrecioUnitario);

    /// <summary>Material comprometido en la orden (egresos menos reintegros).</summary>
    public sealed record MaterialCierre(int RepuestoId, string SKU, string Nombre, bool Recuperable, int Comprometida);

    public sealed class CierreOrdenFormulario
    {
        public int OrdenTrabajoId { get; init; }
        public EstadoOrden EstadoActual { get; init; }
        public ResultadoCierreOrden ResultadoPrevisto { get; init; }
        public bool DiagnosticoCobrable { get; init; }
        public decimal? CostoDiagnostico { get; init; }
        public bool AmpliacionPendiente { get; init; }
        public List<TrabajoCierre> Trabajos { get; init; } = new();
        public List<MaterialCierre> Materiales { get; init; } = new();
    }

    public sealed class CerrarOrdenRequest
    {
        public int OrdenTrabajoId { get; set; }
        public MotivoCierreOrden Motivo { get; set; }
        public string? Detalle { get; set; }

        /// <summary>PresupuestoVersionItemId -> cantidad realizada (0 si no figura).</summary>
        public Dictionary<int, int?> Realizadas { get; set; } = new();

        /// <summary>RepuestoId -> cantidad utilizada (obligatorio para cada material comprometido; 0 explícito si no se utilizó, nulo/ausente = no informada).</summary>
        public Dictionary<int, int?> Utilizadas { get; set; } = new();
    }
}
