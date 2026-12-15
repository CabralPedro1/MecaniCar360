using MecaniCar360.Models;
using MecaniCar360.Models.Enums;

namespace MecaniCar360.Patterns.State;

public sealed class EstadoAprobado : EstadoOrdenBase
{
    public override EstadoOrden Estado => EstadoOrden.Aprobado;
    public override IReadOnlyCollection<EstadoOrden> Destinos { get; } = [EstadoOrden.EnReparacion, EstadoOrden.Finalizado];
    public override bool AdmiteTrabajoTecnico => true;
    public override bool AdmiteSalidaStock => true;
    public override bool AdmiteCierre => true;
    public override bool AdmiteAmpliacion => true;
}
