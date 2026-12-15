namespace MecaniCar360.Models.Enums
{
    public enum TipoMovimientoStock
    {
        IngresoCompra,
        EgresoOrdenTrabajo,
        Ajuste,
        /// <summary>Devolución al inventario de material comprometido en una orden (cierre, cancelación o reducción de versión).</summary>
        ReintegroOrdenTrabajo
    }

}
