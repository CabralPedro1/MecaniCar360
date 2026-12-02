namespace MecaniCar360.Patterns.Strategy
{
    /// Descuenta un importe fijo, acotado al subtotal para no generar totales negativos.
    public sealed class DescuentoFijoStrategy : IDescuentoStrategy
    {
        public string Nombre => "Fijo";

        public decimal CalcularDescuento(decimal subtotal, decimal valor)
        {
            if (valor <= 0m || subtotal <= 0m) return 0m;
            return Math.Round(Math.Min(valor, subtotal), 2, MidpointRounding.AwayFromZero);
        }
    }
}
