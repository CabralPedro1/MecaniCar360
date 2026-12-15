using MecaniCar360.Models;
using MecaniCar360.Models.Enums;

namespace MecaniCar360.Patterns.State;

/// <summary>Resuelve el estado concreto que corresponde al valor persistido.</summary>
public static class EstadosOrden
{
    private static readonly IReadOnlyDictionary<EstadoOrden, IEstadoOrden> Estados =
        new IEstadoOrden[]
        {
            new EstadoPendiente(), new EstadoDiagnostico(), new EstadoEsperandoAprobacion(), new EstadoAprobado(),
            new EstadoEnReparacion(), new EstadoFinalizado(), new EstadoRechazado(), new EstadoEntregado()
        }.ToDictionary(e => e.Estado);

    public static IEstadoOrden Para(EstadoOrden estado) =>
        Estados.TryGetValue(estado, out var e)
            ? e : throw new InvalidOperationException($"Estado de orden no válido: {(int)estado}.");
}
