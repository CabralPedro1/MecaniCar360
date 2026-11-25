using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Security.Claims;
using MecaniCar360.Attributes;
using MecaniCar360.Controllers;
using MecaniCar360.Models.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Xunit;

namespace MecaniCar360.Tests;

public class AceptacionPresentacionPrivacidadTests
{
    public static IEnumerable<object[]> RutasAdministrativas()
    {
        var nombres = new[] { "Index", "Detalle", "Crear", "Editar", "Activar", "Desactivar", "AdministrarRoles", "AsignarRol", "QuitarRol" };
        foreach (var metodo in typeof(PersonaController).GetMethods().Where(m => nombres.Contains(m.Name)))
            foreach (var perfil in new[] { "ADMIN", "CAJA", "CLIENTE" })
                yield return new object[] { metodo.Name, metodo.GetParameters().Select(p => p.ParameterType).ToArray(), perfil };
    }

    [Theory, MemberData(nameof(RutasAdministrativas))]
    public async Task FiltroAdministrativo_ProtegeGetYPost(string nombre, Type[] parametros, string perfil)
    {
        var metodo = typeof(PersonaController).GetMethod(nombre, parametros)!;
        Assert.NotNull(metodo.GetCustomAttribute<AdminEfectivoAttribute>());
        if (metodo.GetCustomAttribute<HttpPostAttribute>() != null)
            Assert.NotNull(metodo.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, "7"), new Claim(ClaimTypes.Role, "ADMIN") }, "Test")) };
        var contexto = new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>());
        // Incluso con un claim ADMIN, decide la comprobación efectiva, no el claim.
        var verificar = typeof(AdminEfectivoAttribute).GetMethod("VerificarAsync", BindingFlags.NonPublic | BindingFlags.Static)!;
        Func<int, Task<bool>> efectivo = id => Task.FromResult(id == 7 && perfil == "ADMIN");
        await (Task)verificar.Invoke(null, new object[] { contexto, efectivo })!;
        if (perfil == "ADMIN") Assert.Null(contexto.Result);
        else Assert.IsType<ForbidResult>(contexto.Result);
    }

    [Fact]
    public async Task FiltroPublico_SinSesion_DesafiaSinConsultarServicios()
    {
        var contexto = new AuthorizationFilterContext(new ActionContext(new DefaultHttpContext(),
            new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>());
        await new AdminEfectivoAttribute().OnAuthorizationAsync(contexto);
        Assert.IsType<ChallengeResult>(contexto.Result);
    }

    [Theory]
    [InlineData(typeof(ActivarClienteViewModel))]
    [InlineData(typeof(ActivarAdminViewModel))]
    [InlineData(typeof(RestablecerPasswordClienteViewModel))]
    [InlineData(typeof(CompletarDatosViewModel))]
    public void ComparacionYObligatoriedad_EnEspanol(Type tipo)
    {
        var model = Activator.CreateInstance(tipo)!;
        tipo.GetProperty("Password")!.SetValue(model, "Aa123456!");
        tipo.GetProperty("ConfirmarPassword")!.SetValue(model, "Otro123!");
        var propiedad = tipo.GetProperty("ConfirmarPassword")!;
        var comparacion = propiedad.GetCustomAttribute<CompareAttribute>()!;
        var resultado = comparacion.GetValidationResult("Otro123!", new ValidationContext(model) { MemberName = "ConfirmarPassword" });
        Assert.Equal("Las contraseñas ingresadas no coinciden", resultado!.ErrorMessage);
        Assert.Equal("Confirmar contraseña", propiedad.GetCustomAttribute<DisplayAttribute>()!.Name);
        var requerida = tipo.GetProperty("Password")!.GetCustomAttribute<RequiredAttribute>()!;
        Assert.False(requerida.IsValid(""));
        Assert.Contains("contraseña", requerida.ErrorMessage!);
        tipo.GetProperty("ConfirmarPassword")!.SetValue(model, "Aa123456!");
        Assert.Null(comparacion.GetValidationResult("Aa123456!", new ValidationContext(model) { MemberName = "ConfirmarPassword" }));
    }

    [Fact]
    public void FichaYConsumidores_UsanClientesSinExponerPersonal()
    {
        var fuente = CalificacionEntregaTests.Fuente;
        Assert.Contains("asp-action=\"Crear\"", fuente("Views/Persona/Cliente.cshtml"));
        Assert.Contains("asp-route-personaId=\"@Model.Cliente.Id\"", fuente("Views/Persona/Cliente.cshtml"));
        Assert.Contains("ObtenerClienteOperativoAsync", fuente("Controllers/TurnoController.cs"));
        Assert.DoesNotContain("_personaService.ObtenerPorIdAsync", fuente("Controllers/TurnoController.cs"));
        Assert.DoesNotContain("_personaService.ObtenerPorIdAsync", fuente("Controllers/VehiculoController.cs"));
        Assert.DoesNotContain("cliente.Email", fuente("Views/Persona/Clientes.cshtml"));
        Assert.DoesNotContain("cliente.Telefono", fuente("Views/Persona/Clientes.cshtml"));
        Assert.DoesNotContain("asp-action=\"Vincular\"", fuente("Views/PortalCliente/Index.cshtml"));
        Assert.Contains("asp-action=\"SolicitarEnlace\"", fuente("Views/SeguridadCliente/Cuenta.cshtml"));
        Assert.DoesNotContain("asp-action=\"Vincular\"", fuente("Views/GoogleCliente/Seguridad.cshtml"));
    }
}
