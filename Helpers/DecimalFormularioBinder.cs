using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Binders;

namespace MecaniCar360.Helpers;

// Sólo cambia los decimales de formulario. Query, ruta y JSON mantienen sus reglas MVC.
public sealed class DecimalFormularioBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        var type = context.Metadata.UnderlyingOrModelType;
        if (type != typeof(decimal) || (context.BindingInfo.BindingSource is { } source &&
            !source.CanAcceptDataFrom(BindingSource.Form))) return null;
        return new DecimalFormularioBinder(new DecimalModelBinder(
            NumberStyles.Float | NumberStyles.AllowThousands,
            context.Services.GetRequiredService<ILoggerFactory>()));
    }
}

public sealed class DecimalFormularioBinder(IModelBinder fallback) : IModelBinder
{
    private static readonly Regex Formato = new(@"\A[+-]?(?:[0-9]+(?:[.,][0-9]*)?|[.,][0-9]+)\z",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public async Task BindModelAsync(ModelBindingContext context)
    {
        var form = (context.ValueProvider as IBindingSourceValueProvider)?.Filter(BindingSource.Form);
        var value = form?.GetValue(context.ModelName) ?? ValueProviderResult.None;
        if (value == ValueProviderResult.None) { await fallback.BindModelAsync(context); return; }
        context.ModelState.SetModelValue(context.ModelName, value);
        var text = value.FirstValue?.Trim();
        if (value.Length == 1 && string.IsNullOrEmpty(text) && context.ModelMetadata.IsReferenceOrNullableType)
        { context.Result = ModelBindingResult.Success(null); return; }
        // No admitir agrupación de miles, exponentes ni valores múltiples. No redondear.
        if (value.Length == 1 && text is { Length: > 0 and <= 100 } && Formato.IsMatch(text) &&
            decimal.TryParse(text.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var amount))
        { context.Result = ModelBindingResult.Success(amount); return; }
        context.ModelState.TryAddModelError(context.ModelName,
            "Ingrese un importe válido, sin separadores de miles y con punto o coma decimal.");
    }
}