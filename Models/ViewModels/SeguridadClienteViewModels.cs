using System.ComponentModel.DataAnnotations;

namespace MecaniCar360.Models.ViewModels;

public sealed class VerificarCorreoClienteViewModel
{
    [Required, StringLength(4096)] public string Codigo { get; set; } = "";
}

public sealed class RestablecerPasswordClienteViewModel
{
    [Required, StringLength(43, MinimumLength = 43)] public string Token { get; set; } = "";
    [Display(Name = "Contraseña"), Required(ErrorMessage = "Ingrese la contraseña."), DataType(DataType.Password)] public string Password { get; set; } = "";
    [Display(Name = "Confirmar contraseña"), Required(ErrorMessage = "Confirme la contraseña."), DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "Las contraseñas ingresadas no coinciden")]
    public string ConfirmarPassword { get; set; } = "";
}

public sealed class RecuperarPasswordClienteViewModel
{
    [Required, EmailAddress, StringLength(100)] public string Email { get; set; } = "";
}
