using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
namespace MecaniCar360.Models;

public sealed class SesionAuditoria
{
    public const string Claim = "mc360.audit-session";
    public Guid Id { get; set; }
    public int UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    [MaxLength(1000)] public string RolesInicio { get; set; } = "";
    public DateTime InicioUtc { get; set; }
    public DateTime? CierreUtc { get; set; }
    [MaxLength(40)] public string? MotivoCierre { get; set; }
    public ICollection<Auditoria> Eventos { get; set; } = new List<Auditoria>();

    public static Guid? LeerId(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true) return null;
        var claims = principal.FindAll(Claim).ToArray();
        if (claims.Length == 0) return null; // Eventos no web y cookies anteriores: nunca inventar correlación.
        if (claims.Length != 1 || !Guid.TryParseExact(claims[0].Value, "N", out var id) || id == Guid.Empty)
            throw new UnauthorizedAccessException("Identificador de sesión inválido.");
        return id;
    }
}
