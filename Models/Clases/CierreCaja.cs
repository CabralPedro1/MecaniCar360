using System.ComponentModel.DataAnnotations;
namespace MecaniCar360.Models;

/// Arqueo de lo cobrado desde el cierre anterior. No se modifica: una corrección posterior entra en el cierre siguiente.
public sealed class CierreCaja
{
    public int Id { get; set; }
    public DateTime Desde { get; set; }
    public DateTime Hasta { get; set; }
    public decimal Efectivo { get; set; }
    public decimal TarjetaCredito { get; set; }
    public decimal TarjetaDebito { get; set; }
    public decimal Transferencia { get; set; }
    /// Billetes que ya estaban en la caja para dar vuelto.
    public decimal FondoInicial { get; set; }
    public decimal EfectivoContado { get; set; }
    [MaxLength(500)] public string? Observaciones { get; set; }
    public int UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;

    public decimal Total => Efectivo + TarjetaCredito + TarjetaDebito + Transferencia;
    public decimal EfectivoEsperado => FondoInicial + Efectivo;
    public decimal Diferencia => EfectivoContado - EfectivoEsperado;
}
