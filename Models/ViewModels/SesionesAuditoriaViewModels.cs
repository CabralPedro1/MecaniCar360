using System.ComponentModel.DataAnnotations;
namespace MecaniCar360.Models.ViewModels;

public sealed class SesionAuditoriaFiltro : IValidatableObject
{
    [Range(1, int.MaxValue)] public int? UsuarioId { get; set; }
    public DateTime? Desde { get; set; }
    public DateTime? Hasta { get; set; }
    [RegularExpression("SinCierre|Cerrada")] public string? Estado { get; set; }
    [StringLength(100)] public string? Accion { get; set; }
    public int Pagina { get; set; } = 1;
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Desde?.Date > Hasta?.Date) yield return new("La fecha inicial no puede superar la final.");
    }
    public Dictionary<string, string> Rutas(int pagina) => new()
    { ["Pagina"] = pagina.ToString(), ["UsuarioId"] = UsuarioId?.ToString() ?? "", ["Desde"] = Desde?.ToString("yyyy-MM-dd") ?? "",
      ["Hasta"] = Hasta?.ToString("yyyy-MM-dd") ?? "", ["Estado"] = Estado ?? "", ["Accion"] = Accion ?? "" };
}
public sealed class SesionAuditoriaConsulta
{
    public Guid Id { get; set; }
    public int UsuarioId { get; set; }
    public string Usuario { get; set; } = "";
    public string RolesInicio { get; set; } = "";
    public DateTime InicioUtc { get; set; }
    public DateTime? CierreUtc { get; set; }
    public string? MotivoCierre { get; set; }
    public string Estado => CierreUtc.HasValue ? "Cierre registrado" : "Sin cierre registrado";
}
public sealed class SesionesAuditoriaPagina
{
    public SesionAuditoriaFiltro Filtro { get; set; } = new();
    public List<SesionAuditoriaConsulta> Sesiones { get; set; } = new();
    public int Total { get; set; }
    public int Paginas => Math.Max(1, (int)Math.Ceiling(Total / 25d));
}
public sealed class SesionAuditoriaDetalle
{
    public required SesionAuditoriaConsulta Sesion { get; set; }
    public List<AuditoriaConsultaViewModel> Eventos { get; set; } = new();
    public int Pagina { get; set; }
    public int Total { get; set; }
    public int Paginas => Math.Max(1, (int)Math.Ceiling(Total / 25d));
}
