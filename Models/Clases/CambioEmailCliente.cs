using System.ComponentModel.DataAnnotations;

namespace MecaniCar360.Models;

/// <summary>
/// Solicitud vigente de cambio del correo de acceso de un CLIENTE (autoservicio con verificación del nuevo correo).
/// Una por cuenta; el token sólo se guarda como hash y se consume una vez. Mientras no se confirma, el correo anterior
/// sigue siendo el de acceso. No es una entidad protegida por DVH/DVV (estado transitorio, como el enlace de contraseña).
/// </summary>
public sealed class CambioEmailCliente
{
    [Key] public int UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    [MaxLength(100)] public string NuevoEmail { get; set; } = "";
    [MaxLength(64)] public string TokenHash { get; set; } = "";
    [MaxLength(64)] public string StampHash { get; set; } = "";
    public DateTime FechaCreacion { get; set; }
    public DateTime FechaExpiracion { get; set; }
    public DateTime? FechaConsumida { get; set; }
    public DateTime? FechaInvalidacion { get; set; }
}
