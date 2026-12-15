namespace MecaniCar360.Models.Enums
{
    public enum EstadoPresupuesto
    {
        Pendiente = 0,
        Aprobado = 1,
        Rechazado = 2,
        // Borrador editable, aún no enviado al cliente (valor persistido 3, antes «Modificado»).
        Borrador = 3
    }
}