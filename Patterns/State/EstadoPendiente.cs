using MecaniCar360.Models;
using MecaniCar360.Models.Enums;

namespace MecaniCar360.Patterns.State;

public sealed class EstadoPendiente : EstadoOrdenBase
{
    public override EstadoOrden Estado => EstadoOrden.Pendiente;
    // Aprobado directo: servicio de precio ya aceptado por el cliente, que no requiere diagnóstico ni espera.
    public override IReadOnlyCollection<EstadoOrden> Destinos { get; } = [EstadoOrden.Diagnostico, EstadoOrden.Aprobado, EstadoOrden.Finalizado];
    public override bool AdmiteCierre => true;
}
