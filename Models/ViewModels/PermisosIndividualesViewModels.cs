using MecaniCar360.Services;

namespace MecaniCar360.Models.ViewModels;

/// Permiso que el administrador puede cambiar para la persona. Los que no admiten cambios no se presentan.
public sealed record FilaPermisoIndividual(string Patente, string Modulo, bool Hereda, string Roles,
    string Actual, bool PuedePermitir, bool PuedeDenegar, bool SinEfecto, string? Motivo, IReadOnlyList<string> Requiere)
{
    /// Resultado configurado, sin considerar si la cuenta está activa. Una concesión sin efecto no permite nada.
    public bool Permitido => Actual == "Permitir" && !SinEfecto || Actual == "Heredar" && Hereda;
}

public sealed class PermisosIndividualesViewModel
{
    public int PersonaId { get; set; }
    public string Nombre { get; set; } = "";
    public string Huella { get; set; } = "";
    public bool CuentaActiva { get; set; }
    public IReadOnlyList<string> Roles { get; set; } = Array.Empty<string>();
    public IReadOnlyList<FilaPermisoIndividual> Filas { get; set; } = Array.Empty<FilaPermisoIndividual>();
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
    public bool CuentaInactiva { get; set; }
}
