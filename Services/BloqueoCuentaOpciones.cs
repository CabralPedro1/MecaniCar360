using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace MecaniCar360.Services;

/// <summary>Política de bloqueo temporal por intentos fallidos (SEG-04). Sección <c>Seguridad:BloqueoCuenta</c>.</summary>
public sealed record BloqueoCuentaOpciones(bool Habilitado, int MaxIntentos, int MinutosBloqueo)
{
    public const int MaxIntentosPredeterminado = 5;
    public const int MinutosPredeterminado = 15;
    public static BloqueoCuentaOpciones Predeterminada { get; } = new(true, MaxIntentosPredeterminado, MinutosPredeterminado);

    /// <summary>
    /// Valores fuera de rango (intentos 3–20, minutos 1–1440) se reemplazan por los predeterminados. En Production la
    /// política no puede deshabilitarse por configuración: sólo en Development/Testing.
    /// </summary>
    public static BloqueoCuentaOpciones Leer(IConfiguration cfg, IHostEnvironment? entorno = null)
    {
        var s = cfg.GetSection("Seguridad:BloqueoCuenta");
        var intentos = int.TryParse(s["MaxIntentos"], out var i) ? i : MaxIntentosPredeterminado;
        var minutos = int.TryParse(s["MinutosBloqueo"], out var m) ? m : MinutosPredeterminado;
        if (intentos is < 3 or > 20) intentos = MaxIntentosPredeterminado;
        if (minutos is < 1 or > 1440) minutos = MinutosPredeterminado;
        var habilitado = !bool.TryParse(s["Habilitado"], out var h) || h;
        if (!habilitado && entorno != null && !entorno.IsDevelopment() && !string.Equals(entorno.EnvironmentName, "Testing", StringComparison.OrdinalIgnoreCase))
            habilitado = true;
        return new(habilitado, intentos, minutos);
    }
}
