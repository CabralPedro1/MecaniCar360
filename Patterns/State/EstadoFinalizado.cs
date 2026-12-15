using MecaniCar360.Models;
using MecaniCar360.Models.Enums;

namespace MecaniCar360.Patterns.State;

public sealed class EstadoFinalizado : EstadoOrdenBase
{
    public override EstadoOrden Estado => EstadoOrden.Finalizado;
    public override IReadOnlyCollection<EstadoOrden> Destinos { get; } = [EstadoOrden.Entregado];
    public override bool AdmiteEvidencias => true;
    public override bool AdmiteFacturacion => true;
    public override bool AdmiteEntrega => true;
}
