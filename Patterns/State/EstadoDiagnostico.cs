using MecaniCar360.Models;
using MecaniCar360.Models.Enums;

namespace MecaniCar360.Patterns.State;

public sealed class EstadoDiagnostico : EstadoOrdenBase
{
    public override EstadoOrden Estado => EstadoOrden.Diagnostico;
    public override IReadOnlyCollection<EstadoOrden> Destinos { get; } = [EstadoOrden.EsperandoAprobacion, EstadoOrden.Finalizado];
    public override bool AdmiteTrabajoTecnico => true;
    public override bool AdmiteSalidaStock => true;
    public override bool AdmiteCierre => true;
}
