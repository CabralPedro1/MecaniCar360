using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace MecaniCar360.Helpers;

/// <summary>
/// Mensajes de validación en español para DataAnnotations y para el enlace de modelos, y etiquetas legibles
/// ("ClienteId" → "Cliente") cuando el modelo no declara un nombre visible. No cambia ninguna regla: sólo el texto.
/// </summary>
public sealed partial class ValidacionEspanolProvider : IValidationMetadataProvider, IDisplayMetadataProvider
{
    public void CreateValidationMetadata(ValidationMetadataProviderContext context)
    {
        foreach (var metadato in context.ValidationMetadata.ValidatorMetadata)
        {
            if (metadato is not ValidationAttribute atributo
                || !string.IsNullOrEmpty(atributo.ErrorMessage)
                || !string.IsNullOrEmpty(atributo.ErrorMessageResourceName)) continue;
            var mensaje = MensajePorDefecto(atributo);
            if (mensaje != null) atributo.ErrorMessage = mensaje;
        }
    }

    internal static string? MensajePorDefecto(ValidationAttribute atributo) => atributo switch
    {
        RequiredAttribute => "El campo {0} es obligatorio.",
        StringLengthAttribute { MinimumLength: > 0 } => "El campo {0} debe tener entre {2} y {1} caracteres.",
        StringLengthAttribute => "El campo {0} admite como máximo {1} caracteres.",
        MaxLengthAttribute => "El campo {0} admite como máximo {1} caracteres.",
        MinLengthAttribute => "El campo {0} requiere como mínimo {1} caracteres.",
        RangeAttribute => "El campo {0} debe estar entre {1} y {2}.",
        EmailAddressAttribute => "El campo {0} no es un correo electrónico válido.",
        RegularExpressionAttribute => "El campo {0} no tiene un formato válido.",
        CompareAttribute => "El campo {0} debe coincidir con {1}.",
        PhoneAttribute => "El campo {0} no es un teléfono válido.",
        UrlAttribute => "El campo {0} no es una dirección válida.",
        _ => null
    };

    public void CreateDisplayMetadata(DisplayMetadataProviderContext context)
    {
        if (context.Key.MetadataKind != ModelMetadataKind.Property || string.IsNullOrEmpty(context.Key.Name)) return;
        if (context.Attributes.OfType<DisplayAttribute>().Any(d => !string.IsNullOrEmpty(d.Name))
            || context.Attributes.OfType<DisplayNameAttribute>().Any()) return;
        var etiqueta = Humanizar(context.Key.Name);
        context.DisplayMetadata.DisplayName = () => etiqueta;
    }

    internal static string Humanizar(string propiedad)
    {
        var nombre = propiedad.Length > 2 && propiedad.EndsWith("Id", StringComparison.Ordinal) && char.IsLower(propiedad[^3])
            ? propiedad[..^2] : propiedad;
        var palabras = SeparadorPalabras().Split(nombre).Where(p => p.Length > 0).ToArray();
        if (palabras.Length == 0) return propiedad;
        var texto = string.Join(' ', palabras.Select((p, i) => i == 0 || p.All(char.IsUpper) ? p : p.ToLowerInvariant()));
        return texto;
    }

    [GeneratedRegex(@"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])")]
    private static partial Regex SeparadorPalabras();

    /// <summary>Textos del enlace de modelos (valores no numéricos, fechas inválidas, valores ausentes...).</summary>
    public static void ConfigurarEnlace(DefaultModelBindingMessageProvider mensajes)
    {
        // Recibe el valor ingresado, no el nombre del campo: el texto no puede nombrarlo.
        mensajes.SetValueMustNotBeNullAccessor(_ => "Este campo es obligatorio.");
        mensajes.SetMissingBindRequiredValueAccessor(campo => $"Falta un valor para {campo}.");
        mensajes.SetAttemptedValueIsInvalidAccessor((valor, campo) => $"El valor '{valor}' no es válido para {campo}.");
        mensajes.SetUnknownValueIsInvalidAccessor(campo => $"El valor ingresado no es válido para {campo}.");
        mensajes.SetValueIsInvalidAccessor(valor => $"El valor '{valor}' no es válido.");
        mensajes.SetValueMustBeANumberAccessor(campo => $"El campo {campo} debe ser un número.");
        mensajes.SetMissingKeyOrValueAccessor(() => "Falta un valor.");
        mensajes.SetNonPropertyAttemptedValueIsInvalidAccessor(valor => $"El valor '{valor}' no es válido.");
        mensajes.SetNonPropertyUnknownValueIsInvalidAccessor(() => "El valor ingresado no es válido.");
        mensajes.SetNonPropertyValueMustBeANumberAccessor(() => "El valor debe ser un número.");
    }
}
