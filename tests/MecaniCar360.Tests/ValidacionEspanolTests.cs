using System.ComponentModel.DataAnnotations;
using System.Reflection;
using MecaniCar360.Helpers;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Xunit;

namespace MecaniCar360.Tests;

public class ValidacionEspanolTests
{
    private sealed class Formulario
    {
        [Required] public int ClienteId { get; set; }
        [Required, StringLength(10)] public string? Motivo { get; set; }
        public string? FechaNacimiento { get; set; }
    }

    private static (DisplayMetadataProviderContext Visual, ValidationMetadataProviderContext Validacion) Metadatos(string propiedad)
    {
        var info = typeof(Formulario).GetProperty(propiedad)!;
        var identidad = ModelMetadataIdentity.ForProperty(info, info.PropertyType, typeof(Formulario));
        var atributos = ModelAttributes.GetAttributesForProperty(typeof(Formulario), info, info.PropertyType);
        var proveedor = new ValidacionEspanolProvider();
        var visual = new DisplayMetadataProviderContext(identidad, atributos);
        var validacion = new ValidationMetadataProviderContext(identidad, atributos);
        // MVC carga los atributos antes de ejecutar los proveedores personalizados.
        foreach (var atributo in atributos.PropertyAttributes!.OfType<ValidationAttribute>())
            validacion.ValidationMetadata.ValidatorMetadata.Add(atributo);
        proveedor.CreateDisplayMetadata(visual);
        proveedor.CreateValidationMetadata(validacion);
        return (visual, validacion);
    }

    [Theory]
    [InlineData("ClienteId", "Cliente")]
    [InlineData("FechaNacimiento", "Fecha nacimiento")]
    public void EtiquetasVisiblesSeHumanizan(string propiedad, string esperado) =>
        Assert.Equal(esperado, Metadatos(propiedad).Visual.DisplayMetadata.DisplayName!());

    [Fact]
    public void LosAtributosDeValidacionUsanMensajesEnEspanol()
    {
        var mensajes = Metadatos("Motivo").Validacion.ValidationMetadata.ValidatorMetadata
            .OfType<ValidationAttribute>().Select(a => a.ErrorMessage).ToList();
        Assert.NotEmpty(mensajes);
        Assert.All(mensajes, m => Assert.StartsWith("El campo {0}", m));
        Assert.DoesNotContain(mensajes, m => m!.Contains("field", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ElEnlaceDeModeloNoDevuelveTextoEnIngles()
    {
        var proveedor = new DefaultModelBindingMessageProvider();
        ValidacionEspanolProvider.ConfigurarEnlace(proveedor);
        Assert.DoesNotContain("The ", proveedor.ValueMustNotBeNullAccessor("x"));
        Assert.DoesNotContain("The ", proveedor.AttemptedValueIsInvalidAccessor("a", "Cliente"));
        Assert.DoesNotContain("The ", proveedor.MissingBindRequiredValueAccessor("Cliente"));
    }

    [Theory]
    [InlineData(new string[] { "CAJA", "MECANICO" }, "Caja · Mecánico")]
    [InlineData(new string[] { "STOCK" }, "Depósito")]
    [InlineData(new string[0], "Mi cuenta")]
    public void ElPerfilVisibleLista_losRolesDelUsuario(string[] roles, string esperado)
    {
        var metodo = typeof(PresentacionCuentaService).GetMethod("PerfilVisible", BindingFlags.NonPublic | BindingFlags.Static)!;
        Assert.Equal(esperado, (string)metodo.Invoke(null, new object[] { roles })!);
    }
}
