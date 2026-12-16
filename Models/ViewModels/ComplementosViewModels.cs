using System.ComponentModel.DataAnnotations;

namespace MecaniCar360.Models.ViewModels;

public sealed class AuditoriaConsultaViewModel
{
    public int Id { get; set; }
    public int? UsuarioId { get; set; }
    public DateTime Fecha { get; set; }
    public string? Actor { get; set; }
    public string Accion { get; set; } = "";
    public string Entidad { get; set; } = "";
    public int? EntidadId { get; set; }
    public string? Descripcion { get; set; }
    public Guid? SesionAuditoriaId { get; set; }
    public DateTime? FechaUtc { get; set; }
    public string? Resultado { get; set; }
    /// <summary>Nombre ACTUAL de la persona (Entidad = "Persona"); no es un dato histórico del evento. Sólo presentación.</summary>
    public string? PersonaNombreActual { get; set; }
    public DateTime FechaPresentacion => FechaUtc ?? Fecha;
    public string BaseFecha => FechaUtc.HasValue ? "UTC" : "local histórica";
    public string Modulo => CatalogoAuditoria.Describir(Accion).Modulo;
    public string Etiqueta => CatalogoAuditoria.Describir(Accion).Etiqueta;
}

public sealed class CalificacionViewModel
{
    [Range(1, int.MaxValue)] public int OrdenTrabajoId { get; set; }
    [Range(1, 5)] public int Puntuacion { get; set; } = 5;
    [StringLength(1000)] public string? Comentario { get; set; }
}

public sealed class AuditoriaFiltroViewModel : IValidatableObject
{
    [DataType(DataType.Date)] public DateTime? Desde { get; set; }
    [DataType(DataType.Date)] public DateTime? Hasta { get; set; }
    [Range(1, int.MaxValue)] public int? UsuarioId { get; set; }
    [StringLength(100)] public string? Accion { get; set; }
    [StringLength(40)] public string? Modulo { get; set; }
    [StringLength(100)] public string? Entidad { get; set; }
    [Range(1, int.MaxValue)] public int? EntidadId { get; set; }
    [RegularExpression("Exito|Rechazado|Fallo")] public string? Resultado { get; set; }
    public int Pagina { get; set; } = 1;
    public Dictionary<string, string> Rutas(int pagina) => new()
    {
        ["Pagina"] = pagina.ToString(), ["Desde"] = Desde?.ToString("yyyy-MM-dd") ?? "", ["Hasta"] = Hasta?.ToString("yyyy-MM-dd") ?? "",
        ["UsuarioId"] = UsuarioId?.ToString() ?? "", ["Accion"] = Accion ?? "", ["Modulo"] = Modulo ?? "",
        ["Entidad"] = Entidad ?? "", ["EntidadId"] = EntidadId?.ToString() ?? "", ["Resultado"] = Resultado ?? ""
    };
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Desde?.Date > Hasta?.Date)
            yield return new ValidationResult("La fecha inicial no puede superar la final.", new[] { nameof(Desde), nameof(Hasta) });
    }
}
public sealed class AuditoriaPaginaViewModel
{
    public const int TamanoPagina = 25;
    public AuditoriaFiltroViewModel Filtro { get; set; } = new();
    public List<AuditoriaConsultaViewModel> Registros { get; set; } = new();
    public int Total { get; set; }
    public int Paginas => Math.Max(1, (int)Math.Ceiling(Total / (double)TamanoPagina));
}
