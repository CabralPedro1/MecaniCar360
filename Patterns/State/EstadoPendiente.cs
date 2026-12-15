using MecaniCar360.Models;
using MecaniCar360.Models.Enums;

namespace MecaniCar360.Patterns.State;

public sealed class EstadoPendiente : EstadoOrdenBase
{
    public override EstadoOrden Estado => EstadoOrden.Pendiente;
    public override IReadOnlyCollection<EstadoOrden> Destinos { get; } = [EstadoOrden.Diagnostico, EstadoOrden.Finalizado];
    public override bool AdmiteCierre => true;
}
