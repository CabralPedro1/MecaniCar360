using System.ComponentModel.DataAnnotations;

namespace MecaniCar360.Models.ViewModels
{
    public class CambiarContraseñaViewModel
    {
        [Required(ErrorMessage = "Complete el campo {0}.")]
        [DataType(DataType.Password)]
        [Display(Name = "Contraseña actual")]
        public string ContraseñaActual { get; set; } = string.Empty;

        [Required(ErrorMessage = "Complete el campo {0}.")]
        [DataType(DataType.Password)]
        [Display(Name = "Nueva contraseña")]
        public string NuevaContraseña { get; set; } = string.Empty;

        [Required(ErrorMessage = "Complete el campo {0}.")]
        [Compare(nameof(NuevaContraseña), ErrorMessage = "Las contraseñas ingresadas no coinciden")]
        [DataType(DataType.Password)]
        [Display(Name = "Confirmar nueva contraseña")]
        public string ConfirmarNuevaContraseña { get; set; } = string.Empty;
    }
}
