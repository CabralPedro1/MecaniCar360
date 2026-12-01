namespace MecaniCar360.Models;

/// Datos del taller que encabezan los comprobantes. Registro único: una sola fila,
/// con la clave que genera la base.
public class ConfiguracionNegocio
{
    public int Id { get; set; }

    public required string Nombre { get; set; }

    public string? Cuit { get; set; }

    public string? Direccion { get; set; }

    public string? Telefono { get; set; }

    public string? Email { get; set; }

    /// Logo almacenado en la base para que el comprobante no dependa del sistema de archivos.
    public byte[]? Logo { get; set; }

    public string? LogoTipoContenido { get; set; }

    public DateTime FechaActualizacion { get; set; } = DateTime.UtcNow;
}
