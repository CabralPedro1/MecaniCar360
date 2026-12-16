using MecaniCar360.Helpers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace MecaniCar360.Tests;

public class PoliticaCookiesTests
{
    private sealed class Entorno(string nombre) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = nombre;
        public string ApplicationName { get; set; } = "t";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    [Theory]
    [InlineData("Development", CookieSecurePolicy.SameAsRequest)]
    [InlineData("Testing", CookieSecurePolicy.SameAsRequest)]
    [InlineData("Production", CookieSecurePolicy.Always)]
    [InlineData("Staging", CookieSecurePolicy.Always)]
    [InlineData("", CookieSecurePolicy.Always)]
    [InlineData("Produccion", CookieSecurePolicy.Always)]   // nombre mal escrito: nunca cae en la política laxa
    public void Secure_SoloDesarrolloYPruebasAdmitenHttp(string entorno, CookieSecurePolicy esperado) =>
        Assert.Equal(esperado, PoliticaCookies.Secure(new Entorno(entorno)));

    [Fact]
    public void Program_TodasLasCookiesUsanLaPoliticaPorEntorno_SinSameAsRequestLiteral()
    {
        var program = CalificacionEntregaTests.Fuente("Program.cs");
        Assert.DoesNotContain("CookieSecurePolicy.SameAsRequest", program);
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(program, @"PoliticaCookies\.Secure\(builder\.Environment\)").Count); // autenticación, sesión, antiforgery
        Assert.Contains("AddAntiforgery", program);
        Assert.Contains("options.Cookie.HttpOnly = true;", program);
        Assert.Contains("SameSiteMode.Strict", program);
        Assert.Contains("app.UseHttpsRedirection();", program);
        Assert.Contains("app.UseHsts();", program);
    }
}
