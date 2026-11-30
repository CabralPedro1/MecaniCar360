namespace MecaniCar360.Patterns.Strategy
{
    public sealed class SinDescuentoStrategy : IDescuentoStrategy
    {
        public string Nombre => "Sin descuento";

        public decimal CalcularDescuento(decimal subtotal, decimal valor) => 0m;
    }
}
