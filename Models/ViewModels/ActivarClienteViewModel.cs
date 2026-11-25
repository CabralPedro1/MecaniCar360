using System.ComponentModel.DataAnnotations;
namespace MecaniCar360.Models.ViewModels;

public sealed class ActivarClienteViewModel : DatosRegistroClienteViewModel
{
    [Required, StringLength(43, MinimumLength = 43)] public string Token { get; set; } = "";
    [Required, MaxLength(50), RegularExpression(@"[^@]+")]
    public string Username { get; set; } = "";
    [Display(Name = "Contraseña"), Required(ErrorMessage = "Ingrese la contraseña."), DataType(DataType.Password)] public string Password { get; set; } = "";
    [Display(Name = "Confirmar contraseña"), Required(ErrorMessage = "Confirme la contraseña."), DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "Las contraseñas ingresadas no coinciden")]
    public string ConfirmarPassword { get; set; } = "";
}

public sealed record EstadoCuentaCliente(bool TieneUsuario, bool Habilitado, bool PuedeInvitar, bool InvitacionPendiente,
    string? OrigenInvitacion = null);
