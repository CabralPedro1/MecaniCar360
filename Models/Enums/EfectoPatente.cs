namespace MecaniCar360.Models
{
    /// <summary>
    /// Efecto de una excepción individual sobre una patente. "Heredar" no se persiste: es la ausencia de fila.
    /// </summary>
    public enum EfectoPatente : byte
    {
        Permitir = 1,
        Denegar = 2
    }
}
