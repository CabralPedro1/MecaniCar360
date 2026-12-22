using Xunit;

namespace MecaniCar360.Tests;

public class EnlaceSeguroPresentacionTests
{
    private static string Leer(string ruta)
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz != null && !File.Exists(Path.Combine(raiz.FullName, "MecaniCar360.csproj"))) raiz = raiz.Parent;
        Assert.NotNull(raiz);
        return File.ReadAllText(Path.Combine(raiz!.FullName, ruta));
    }

    [Theory]
    [InlineData("ActivacionCliente/Abrir")]
    [InlineData("ActivacionCliente/Index")]
    [InlineData("ActivacionCliente/Completada")]
    [InlineData("ActivacionCliente/NoDisponible")]
    [InlineData("SeguridadCliente/Abrir")]
    [InlineData("SeguridadCliente/Restablecer")]
    [InlineData("SeguridadCliente/NoDisponible")]
    [InlineData("SeguridadCliente/AbrirEmail")]
    [InlineData("SeguridadCliente/ConfirmarEmail")]
    [InlineData("SeguridadCliente/EmailCambiado")]
    [InlineData("ActivacionAdmin/Abrir")]
    [InlineData("ActivacionAdmin/Activar")]
    [InlineData("ActivacionAdmin/Completada")]
    [InlineData("ActivacionAdmin/NoDisponible")]
    public void PaginaMantieneAislamientoYRecursosLocales(string pagina)
    {
        var vista = Leer($"Views/{pagina}.cshtml");
        Assert.Contains("Layout = null", vista);
        Assert.Contains("<partial name=\"_EnlaceSeguroHead\"", vista);
        Assert.Contains("<partial name=\"_EnlaceSeguroCabecera\" /><main class=\"enlace-seguro\">", vista);
        Assert.Contains("</main><partial name=\"_EnlaceSeguroPie\" /></body>", vista);
        Assert.DoesNotContain("style=", vista);
        Assert.DoesNotContain("https://", vista);
        Assert.Contains("no-referrer", vista);
        var head = Leer("Views/Shared/_EnlaceSeguroHead.cshtml");
        Assert.Contains("width=device-width, initial-scale=1.0", head);
        Assert.Contains("~/css/enlace-seguro.css", head);
        Assert.DoesNotContain("<script", head);
        foreach (var parcial in new[] { "_EnlaceSeguroCabecera", "_EnlaceSeguroPie" })
        {
            var html = Leer($"Views/Shared/{parcial}.cshtml");
            Assert.DoesNotContain("<script", html);
            Assert.DoesNotContain("<a ", html);    // sin enlaces salientes desde páginas con token
        }
    }

    [Theory]
    [InlineData("ActivacionCliente/Index", "ActivacionCliente", "Index")]
    [InlineData("SeguridadCliente/Restablecer", "SeguridadCliente", "Restablecer")]
    public void FormulariosConservanPostTokenOcultoYAntiforgery(string pagina, string controller, string action)
    {
        var vista = Leer($"Views/{pagina}.cshtml");
        Assert.Contains($"asp-controller=\"{controller}\" asp-action=\"{action}\" method=\"post\"", vista);
        Assert.Contains("@Html.AntiForgeryToken()", vista);
        Assert.Contains("<input asp-for=\"Token\" type=\"hidden\"", vista);
        Assert.Contains("if (!ViewData.ModelState.IsValid)", vista);
        Assert.Contains("asp-validation-summary=\"ModelOnly\" role=\"alert\"", vista);
        Assert.DoesNotContain("asp-validation-summary=\"All\"", vista);
        foreach (var campo in new[] { "Password", "ConfirmarPassword", "Token" })
            Assert.Contains($"asp-validation-for=\"{campo}\"", vista);
    }
}
