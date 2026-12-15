using MecaniCar360.Models;
using MecaniCar360.Models.Enums;

namespace MecaniCar360.Patterns.State;

public sealed class EstadoRechazado : EstadoOrdenBase
{
    public override EstadoOrden Estado => EstadoOrden.Rechazado;
    public override IReadOnlyCollection<EstadoOrden> Destinos { get; } = [EstadoOrden.EsperandoAprobacion, EstadoOrden.Finalizado, EstadoOrden.Entregado];
    public override bool AdmiteCierre => true;
    public override bool AdmiteTrabajoTecnico => true;
    public override bool AdmiteFacturacion => true;
    public override bool AdmiteEntrega => true;
}
