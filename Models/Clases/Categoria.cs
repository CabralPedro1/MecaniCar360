namespace MecaniCar360.Models;

/// Clasificación de repuestos. Requerimiento R06 del documento de alcance.
public class Categoria
{
    public int Id { get; set; }

    public required string Nombre { get; set; }

    public string? Descripcion { get; set; }

    public bool Activo { get; set; } = true;

    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;

    public List<Repuesto> Repuestos { get; set; } = new();
}
