namespace MecaniCar360.Models.ViewModels;

public sealed class InicioOperativoViewModel
{
    public bool EsPortal { get; set; }
    public bool VerDetalle { get; set; }
    public List<OrdenTrabajo>? Pendientes { get; set; }
    public bool EsCaja { get; set; }
    public string Titulo { get; set; } = "";
    public List<AccesoOperativo> Accesos { get; set; } = new();
    public List<Turno> Turnos { get; set; } = new();
    public List<OrdenTrabajo> Ordenes { get; set; } = new();
    public List<ExistenciaOperativa> Existencias { get; set; } = new();
    public bool VerTurnos { get; set; }
    public bool VerOrdenes { get; set; }
    public bool VerExistencias { get; set; }
}
public sealed record AccesoOperativo(string Texto, string Controller, string Action);
public sealed record ExistenciaOperativa(int Id, string Nombre, int Actual, int Minimo);
