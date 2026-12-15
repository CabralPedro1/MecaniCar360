using MecaniCar360.Models;
using MecaniCar360.Models.Enums;

namespace MecaniCar360.Patterns.State;

public sealed class EstadoEntregado : EstadoOrdenBase
{
    public override EstadoOrden Estado => EstadoOrden.Entregado;
    public override IReadOnlyCollection<EstadoOrden> Destinos { get; } = [];
    public override bool AdmiteCalificacion => true;
    protected override string MensajeRechazo(EstadoOrden destino) =>
        "La orden ya fue entregada y no puede cambiar de estado.";
}
