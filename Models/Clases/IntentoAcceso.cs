using System.ComponentModel.DataAnnotations;

namespace MecaniCar360.Models
{
    /// <summary>
    /// Estado volátil de intentos de autenticación fallidos por cuenta (SEG-04). Una fila por usuario con fallos
    /// consecutivos; se elimina al autenticar con éxito o al restablecer la contraseña mediante enlace verificado.
    /// No es una entidad protegida por DVH/DVV: es un contador operativo, no un dato de negocio.
    /// </summary>
    public class IntentoAcceso
    {
        [Key] public int UsuarioId { get; set; }
        public Usuario Usuario { get; set; } = null!;
        public int Fallidos { get; set; }
        public DateTime UltimoFalloUtc { get; set; }
        public DateTime? BloqueadoHastaUtc { get; set; }
    }
}
