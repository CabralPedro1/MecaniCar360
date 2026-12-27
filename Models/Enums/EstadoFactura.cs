namespace MecaniCar360.Models.Enums
{
    public enum EstadoFactura
    {
        Emitida = 0,
        Pagada = 1,
        // Se conserva con su número; la orden puede facturarse de nuevo.
        Anulada = 2
    }
}