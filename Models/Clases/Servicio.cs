namespace MecaniCar360.Models;

/// Servicio que el taller ofrece al reservar un turno, con su precio vigente.
/// Los turnos copian nombre y precio al reservar: editar el catálogo no altera los ya tomados.
public class Servicio
{
    public int Id { get; set; }

    public required string Nombre { get; set; }

    public string? Descripcion { get; set; }

    public decimal Precio { get; set; }

    public bool Activo { get; set; } = true;

    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
}
