using System.Text.RegularExpressions;

namespace MecaniCar360.Helpers;

// Patentes argentinas: formato Mercosur (AA123BB) y formato anterior (ABC123).
public static partial class PatenteVehiculo
{
    public const string MensajeFormato = "La patente debe tener el formato AA123BB o ABC123.";

    // Conjunto único de separadores que se ignoran, compartido con la comparación en SQL
    // (VehiculoService.ConPatenteCanonica): espacio, tabulación, espacio duro, guion y punto.
    public static readonly IReadOnlyList<string> Separadores = new[] { " ", "\t", " ", "-", "." };

    // Sin separadores y en mayúsculas: "ab-123 cd" y "AB123CD" son la misma patente.
    public static string Normalizar(string? patente)
    {
        var resultado = patente ?? string.Empty;
        foreach (var separador in Separadores) resultado = resultado.Replace(separador, string.Empty);
        return resultado.ToUpperInvariant();
    }

    public static bool FormatoValido(string? patente) => patente != null && Formato().IsMatch(patente);

    // Devuelve el mensaje de error o null. El formato se exige sólo cuando la patente es nueva o cambia
    // de forma canónica, para no bloquear la edición de vehículos registrados antes de esta regla: si la
    // patente no cambió (p. ej. "123abc" frente a la histórica "123-ABC"), se conserva el valor guardado.
    // La patente vacía la informa la validación general del vehículo.
    public static string? Validar(string? ingresada, string? actual, out string normalizada)
    {
        normalizada = Normalizar(ingresada);
        if (normalizada.Length == 0) return null;
        if (actual != null && normalizada == Normalizar(actual)) { normalizada = actual; return null; }
        return FormatoValido(normalizada) ? null : MensajeFormato;
    }

    [GeneratedRegex(@"^(?:[A-Z]{2}[0-9]{3}[A-Z]{2}|[A-Z]{3}[0-9]{3})$")]
    private static partial Regex Formato();
}
