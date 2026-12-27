namespace MecaniCar360.Models.Enums
{
    public enum EstadoPago
    {
        // Pendiente: valor inicial que el Strategy de pago resuelve a Pagado; no se persiste.
        Pendiente = 0,
        Pagado = 1,
        Anulado = 2
    }
}
