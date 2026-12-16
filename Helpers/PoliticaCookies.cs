using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

namespace MecaniCar360.Helpers;

/// <summary>
/// Política de cookies por entorno (SEG-06). Sólo Development y Testing admiten HTTP local (<c>SameAsRequest</c>);
/// cualquier otro entorno —incluido uno sin nombre o mal escrito— exige <c>Secure</c> (<c>Always</c>).
/// </summary>
public static class PoliticaCookies
{
    public static CookieSecurePolicy Secure(IHostEnvironment entorno) =>
        entorno.IsDevelopment() || string.Equals(entorno.EnvironmentName, "Testing", StringComparison.OrdinalIgnoreCase)
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
}
