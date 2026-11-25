namespace MecaniCar360.Models;

// Catálogo informativo: excluido deliberadamente de DVH/DVV. No condiciona stock ni aprobación.
public class RepuestoModeloCompatible
{
    public int RepuestoId { get; set; }
    public Repuesto Repuesto { get; set; } = null!;
    public int ModeloId { get; set; }
    public Modelo Modelo { get; set; } = null!;
}
