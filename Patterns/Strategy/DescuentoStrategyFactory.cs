using MecaniCar360.Models.Enums;

namespace MecaniCar360.Patterns.Strategy
{
    public static class DescuentoStrategyFactory
    {
        public static IDescuentoStrategy Crear(TipoDescuento tipo)
        {
            return tipo switch
            {
                TipoDescuento.SinDescuento => new SinDescuentoStrategy(),
                TipoDescuento.Fijo => new DescuentoFijoStrategy(),
                TipoDescuento.Porcentual => new DescuentoPorcentualStrategy(),

                _ => throw new NotImplementedException("Tipo de descuento no soportado")
            };
        }
    }
}
