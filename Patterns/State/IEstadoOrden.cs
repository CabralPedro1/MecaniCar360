using MecaniCar360.Models;
using MecaniCar360.Models.Enums;

namespace MecaniCar360.Patterns.State;

/// <summary>
/// Estado de una orden de trabajo (patrón State). Cada estado concreto conoce sus transiciones permitidas
/// y qué operaciones del taller admite. No consulta datos, no autoriza y no abre transacciones:
/// eso permanece en los servicios.
/// </summary>
public interface IEstadoOrden
{
    EstadoOrden Estado { get; }
    IReadOnlyCollection<EstadoOrden> Destinos { get; }

    /// <summary>Trabajo técnico en curso: diagnóstico, presupuesto, costo de diagnóstico y reparación.</summary>
    bool AdmiteTrabajoTecnico { get; }
    bool AdmiteEvidencias { get; }
    bool AdmiteSalidaStock { get; }
    bool AdmiteFacturacion { get; }
    bool AdmiteEntrega { get; }
    bool AdmiteCalificacion { get; }

    /// <summary>Se puede cerrar sin reparación o cancelar la reparación (la orden pasa a Finalizado con registro de cierre).</summary>
    bool AdmiteCierre { get; }

    /// <summary>El presupuesto aprobado puede ampliarse sin invalidar la aprobación vigente: la orden conserva su estado mientras se decide.</summary>
    bool AdmiteAmpliacion { get; }

    bool PuedeTransicionarA(EstadoOrden destino);

    /// <summary>Cambia el estado de la orden y registra el historial. Lanza InvalidOperationException si la transición no es válida.</summary>
    void Transicionar(OrdenTrabajo orden, EstadoOrden destino);
}
