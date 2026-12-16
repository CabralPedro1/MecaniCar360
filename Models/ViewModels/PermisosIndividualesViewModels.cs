using MecaniCar360.Services;

namespace MecaniCar360.Models.ViewModels;

public sealed record FilaPermisoIndividual(string Patente, string Modulo, string Estado, string Origen, bool Efectiva,
    string Actual, bool PuedePermitir, bool PuedeDenegar, string? NoConfigurable, string? Motivo, IReadOnlyList<string> Requiere);

public sealed class PermisosIndividualesViewModel
{
    public int PersonaId { get; set; }
    public string Nombre { get; set; } = "";
    public string Huella { get; set; } = "";
    public bool CuentaActiva { get; set; }
    public IReadOnlyList<string> Roles { get; set; } = Array.Empty<string>();
    public IReadOnlyList<FilaPermisoIndividual> Filas { get; set; } = Array.Empty<FilaPermisoIndividual>();
    public IReadOnlyList<string> Modulos { get; set; } = Array.Empty<string>();
    public string? FiltroModulo { get; set; }
    public string? FiltroEstado { get; set; }
    public int TotalEfectivas { get; set; }
    public int TotalExcepciones { get; set; }
    /// <summary>Motivo por el que la persona no admite excepciones (ADMIN, cliente, sin rol operativo, inactiva); null si es configurable.</summary>
    public string? NoAdmiteExcepciones { get; set; }
}

public sealed class CambioPermisoForm
{
    public string Patente { get; set; } = "";
    public string Accion { get; set; } = "Heredar";
}

public sealed class ConfirmarPermisosViewModel
{
    public int PersonaId { get; set; }
    public string Nombre { get; set; } = "";
    public string Huella { get; set; } = "";
    public string? Motivo { get; set; }
    public List<CambioPermisoForm> Cambios { get; set; } = new();
    public VistaPreviaPermisos? Vista { get; set; }
}
