using MecaniCar360.Models;
using MecaniCar360.Models.Enums;

namespace MecaniCar360.Patterns.State;

public abstract class EstadoOrdenBase : IEstadoOrden
{
    public abstract EstadoOrden Estado { get; }
    public abstract IReadOnlyCollection<EstadoOrden> Destinos { get; }

    public virtual bool AdmiteTrabajoTecnico => false;
    public virtual bool AdmiteEvidencias => AdmiteTrabajoTecnico;
    public virtual bool AdmiteSalidaStock => false;
    public virtual bool AdmiteFacturacion => false;
    public virtual bool AdmiteEntrega => false;
    public virtual bool AdmiteCalificacion => false;
    public virtual bool AdmiteCierre => false;
    public virtual bool AdmiteAmpliacion => false;

    public bool PuedeTransicionarA(EstadoOrden destino) => Destinos.Contains(destino);

    public void Transicionar(OrdenTrabajo orden, EstadoOrden destino)
    {
        ArgumentNullException.ThrowIfNull(orden);
        if (!PuedeTransicionarA(destino))
            throw new InvalidOperationException(MensajeRechazo(destino));
        orden.EstadoActual = destino;
        orden.HistorialEstados.Add(new OrdenTrabajoEstadoHistorial
        {
            OrdenTrabajoId = orden.Id,
            Estado = destino,
            Fecha = DateTime.Now
        });
    }

    protected virtual string MensajeRechazo(EstadoOrden destino) =>
        $"La orden en estado {Estado} no puede pasar a {destino}.";
}
