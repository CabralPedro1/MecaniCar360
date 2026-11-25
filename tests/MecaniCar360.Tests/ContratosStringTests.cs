using System.Globalization;
using System.Reflection;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace MecaniCar360.Tests;

public class ContratosStringTests
{
    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [InlineData(false, 4)]
    [InlineData(false, 7)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    [InlineData(true, 4)]
    [InlineData(true, 7)]
    public async Task Proveedor_BindingOpcionalesYNormalizacionParaAltaYEdicion(bool editar, int omitidos)
    {
        var campos = new Dictionary<string, StringValues> { ["Nombre"] = "  Proveedor de prueba  " };
        var nombres = new[] { "Apellido", "Telefono", "Email" };
        var valores = new[] { "  Comercial  ", "  1123456789  ", "  proveedor@example.invalid  " };
        for (var i = 0; i < nombres.Length; i++)
            if ((omitidos & (1 << i)) == 0) campos[nombres[i]] = valores[i];
        // Construccion sin inicializadores, como la realizada por MVC antes del binding.
        var entrada = Activator.CreateInstance<Proveedor>();
        var (valido, estado) = await BindAsync(entrada, campos);
        Assert.True(valido, string.Join(";", estado.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage)));
        Assert.True(estado.IsValid);
        for (var i = 0; i < nombres.Length; i++)
            if ((omitidos & (1 << i)) != 0) Assert.Null(typeof(Proveedor).GetProperty(nombres[i])!.GetValue(entrada));

        var destino = editar
            ? new Proveedor { Id = 7, Nombre = "Anterior", Apellido = "Anterior", Telefono = "Anterior", Email = "anterior@example.invalid", Activo = false }
            : new Proveedor { Nombre = entrada.Nombre.Trim() };
        typeof(ProveedorService).GetMethod("CopiarDatos", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { entrada, destino });
        Assert.Equal("Proveedor de prueba", destino.Nombre);
        for (var i = 0; i < nombres.Length; i++)
            Assert.Equal((omitidos & (1 << i)) == 0 ? valores[i].Trim() : "", typeof(Proveedor).GetProperty(nombres[i])!.GetValue(destino));
        if (editar) { Assert.Equal(7, destino.Id); Assert.False(destino.Activo); }

        using var db = Contexto();
        db.Entry(destino).State = editar ? EntityState.Modified : EntityState.Added;
        foreach (var nombre in nombres)
        {
            Assert.False(db.Model.FindEntityType(typeof(Proveedor))!.FindProperty(nombre)!.IsNullable);
            Assert.NotNull(db.Entry(destino).Property(nombre).CurrentValue);
        }
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Proveedor_NombreObligatorioEnMvcYServicio(string? nombre)
    {
        var campos = new Dictionary<string, StringValues>();
        if (nombre != null) campos["Nombre"] = nombre;
        var proveedor = Activator.CreateInstance<Proveedor>();
        var (valido, estado) = await BindAsync(proveedor, campos);
        Assert.False(valido);
        Assert.NotEmpty(estado[nameof(Proveedor.Nombre)]!.Errors);
        Assert.False((bool)typeof(ProveedorService).GetMethod("DatosValidos", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { proveedor })!);
    }

    [Theory]
    [InlineData("Username", null)]
    [InlineData("Username", "")]
    [InlineData("Username", "   ")]
    [InlineData("EmailLogin", null)]
    [InlineData("EmailLogin", "")]
    [InlineData("EmailLogin", "   ")]
    public void Usuario_ConservaValidacionObligatoria(string campo, string? valor)
    {
        var usuario = new Usuario { Username = "cliente-prueba", EmailLogin = "cliente@example.invalid" };
        typeof(Usuario).GetProperty(campo)!.SetValue(usuario, valor);
        var errores = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        Assert.False(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(usuario,
            new System.ComponentModel.DataAnnotations.ValidationContext(usuario), errores, true));
        Assert.Contains(errores, e => e.MemberNames.Contains(campo));
    }

    [Fact]
    public void Usuario_ConservaLongitudesYPasswordOpcionalDelBootstrap()
    {
        var usuario = new Usuario { Username = new string('u', 51), EmailLogin = new string('e', 101), Activo = false, PrimerLogin = true };
        var errores = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        Assert.False(System.ComponentModel.DataAnnotations.Validator.TryValidateObject(usuario,
            new System.ComponentModel.DataAnnotations.ValidationContext(usuario), errores, true));
        Assert.Contains(errores, e => e.MemberNames.Contains("Username"));
        Assert.Contains(errores, e => e.MemberNames.Contains("EmailLogin"));
        Assert.Null(usuario.PasswordHash);
    }

    private static MecaniCarContext Contexto() => new(new DbContextOptionsBuilder<MecaniCarContext>()
        .UseSqlServer("Server=127.0.0.1,1;Database=SoloMetadatos;Integrated Security=true;Connect Timeout=1").Options);

    private static async Task<(bool Valido, ModelStateDictionary Estado)> BindAsync(Proveedor modelo, Dictionary<string, StringValues> campos)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddControllersWithViews();
        await using var app = builder.Build(); // Sin iniciar host, Program de produccion ni SQL.
        using var scope = app.Services.CreateScope();
        var controller = new BindingController { ControllerContext = new ControllerContext {
            HttpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider } } };
        var valido = await controller.TryUpdateModelAsync(modelo, "",
            new FormValueProvider(BindingSource.Form, new FormCollection(campos), CultureInfo.InvariantCulture),
            p => p.Nombre, p => p.Apellido, p => p.Telefono, p => p.Email);
        return (valido, controller.ModelState);
    }

    private sealed class BindingController : Controller { }
}