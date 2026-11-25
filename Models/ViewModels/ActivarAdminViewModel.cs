using System.ComponentModel.DataAnnotations;

namespace MecaniCar360.Models.ViewModels;

public sealed class ActivarAdminViewModel
{
    [Required, StringLength(43, MinimumLength = 43)] public string Token { get; set; } = "";
    [Display(Name = "Contraseña"), Required(ErrorMessage = "Ingrese la contraseña."), DataType(DataType.Password)] public string Password { get; set; } = "";
    [Display(Name = "Confirmar contraseña"), Required(ErrorMessage = "Confirme la contraseña."), DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "Las contraseñas ingresadas no coinciden")]
    public string ConfirmarPassword { get; set; } = "";
    [RegularExpression(@"^\d{6,15}$", ErrorMessage = "El teléfono solo puede contener entre 6 y 15 números.")]
    public string? Telefono { get; set; }
}
