using MecaniCar360.Models;
using MecaniCar360.Models.Enums;

namespace MecaniCar360.Patterns.State;

/// <summary>Contexto de transición usado por los servicios: delega en el estado concreto de la orden.</summary>
public class OrdenStateService
{
    public void CambiarEstado(OrdenTrabajo orden, EstadoOrden destino)
    {
        ArgumentNullException.ThrowIfNull(orden);
        orden.Estado.Transicionar(orden, destino);
    }
}
