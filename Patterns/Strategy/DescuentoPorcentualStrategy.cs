namespace MecaniCar360.Patterns.Strategy
{
    /// Descuenta un porcentaje del subtotal, acotado al rango 0-100.
    public sealed class DescuentoPorcentualStrategy : IDescuentoStrategy
    {
        public string Nombre => "Porcentual";

        public decimal CalcularDescuento(decimal subtotal, decimal valor)
        {
            if (valor <= 0m || subtotal <= 0m) return 0m;
            var porcentaje = Math.Min(valor, 100m);
            return Math.Round(subtotal * porcentaje / 100m, 2, MidpointRounding.AwayFromZero);
        }
    }
}
