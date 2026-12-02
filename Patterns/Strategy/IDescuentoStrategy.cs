namespace MecaniCar360.Patterns.Strategy
{
    /// Estrategia de descuento sobre el subtotal de una factura.
    /// Cada implementación resuelve el importe a descontar; la factura no conoce la fórmula.
    public interface IDescuentoStrategy
    {
        string Nombre { get; }

        /// Devuelve el importe a descontar, nunca mayor al subtotal ni negativo.
        decimal CalcularDescuento(decimal subtotal, decimal valor);
    }
}
