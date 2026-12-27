namespace MecaniCar360.Models.ViewModels;

public sealed record ListaOrdenesViewModel(
    IEnumerable<OrdenTrabajo> Ordenes,
    bool VerDetalle,
    bool EsPortal = false,
    bool MostrarPersonas = false,
    bool Asignar = false,
    bool Tomar = false,
    bool FiltrarEstado = false,
    bool BuscarEnPantalla = true);
