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
    public int Pagina { get; set; } = 1;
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
