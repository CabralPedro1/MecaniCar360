using System.ComponentModel.DataAnnotations;
namespace MecaniCar360.Models;

// Ciclo de vida de un autorregistro público de cliente. Sólo se crea cuando el formulario público
// crea la Persona: su existencia es la marca de origen que habilita el vencimiento y la limpieza.
// No es una entidad DVH: no concede identidad ni permisos. La limpieza revalida sobre datos protegidos.
public sealed class AutorregistroCliente
{
    public const string MotivoActivado = "Activado";
    public const string MotivoVencidoEliminado = "VencidoEliminado";
    public const string MotivoVencidoConservado = "VencidoConservado";

    public int Id { get; set; }
    public int PersonaId { get; set; }
    public Persona Persona { get; set; } = null!;
    [Required, MaxLength(100)] public string EmailNormalizado { get; set; } = "";
    public DateTime FechaSolicitud { get; set; }
    // Vencimiento definitivo: fijo desde la solicitud. Ningún reenvío ni intento lo modifica.
    public DateTime FechaVencimiento { get; set; }
    // Reserva del recordatorio (se libera si el envío falla de forma explícita) y confirmación SMTP.
    public DateTime? FechaReservaRecordatorio { get; set; }
    public DateTime? FechaRecordatorioEnviado { get; set; }
    public DateTime? FechaCierre { get; set; }
    [MaxLength(20)] public string? MotivoCierre { get; set; }
}
