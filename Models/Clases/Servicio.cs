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

    /// Identifica lo que el cliente ve al elegir (nombre, descripción y precio). Si algo cambia, cambia la versión.
    public string VersionVisible()
    {
        var datos = System.Text.Json.JsonSerializer.Serialize(new[] { Nombre, Descripcion ?? "",
            Precio.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) });
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(datos)));
    }
}
