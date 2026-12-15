using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using System.Net;
using MecaniCar360.Controllers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MecaniCar360.Tests;

public class AutenticacionLocalExclusivaTests
{
    [Fact]
    public async Task Http_RutasGoogleNoPublicadas_YAccionesLocalesConservadas()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(o => o.Listen(IPAddress.Loopback, 0));
        builder.Services.AddControllersWithViews().AddApplicationPart(typeof(RegistroClienteController).Assembly);
        await using var app = builder.Build();
        app.MapControllerRoute("default", "{controller=Account}/{action=Login}/{id?}");
        var actions = app.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>().ToArray();
        Assert.DoesNotContain(actions, a => a.ControllerName == "GoogleCliente");
        foreach (var (controller, action) in new[] { ("RegistroCliente", "Index"), ("SeguridadCliente", "Cuenta"),
            ("SeguridadCliente", "Recuperar"), ("SeguridadCliente", "Restablecer"), ("ActivacionCliente", "Index"), ("Account", "Login") })
            Assert.Contains(actions, a => a.ControllerName == controller && a.ActionName == action);
        await app.StartAsync();
        try
        {
            var url = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(url) };
            foreach (var path in new[] { "/GoogleCliente/Ingresar", "/GoogleCliente/Vincular", "/GoogleCliente/Callback", "/signin-google" })
                foreach (var method in new[] { HttpMethod.Get, HttpMethod.Post })
                {
                    using var request = new HttpRequestMessage(method, path);
                    using var response = await client.SendAsync(request);
                    Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
                    Assert.Null(response.Headers.Location);
                    Assert.False(response.Headers.Contains("Set-Cookie"));
                }
        }
        finally { await app.StopAsync(); }
    }

    [Fact]
    public void Migracion_RetiraSoloIdentidadesExternas_YDownNoRecuperaDatos()
    {
        var migracion = new MecaniCar360.Migrations.RetirarIdentidadesExternasGoogle();
        Assert.Equal(2, migracion.UpOperations.Count);
        var control = Assert.IsType<SqlOperation>(migracion.UpOperations[0]);
        Assert.False(control.SuppressTransaction);
        Assert.Contains("u.[PasswordHash] IS NULL", control.Sql);
        Assert.Contains("OR NOT EXISTS", control.Sql);
        Assert.Contains("i.[PersonaId] = u.[PersonaId]", control.Sql);
        Assert.Contains("i.[EmailDestino] = u.[EmailLogin]", control.Sql);
        Assert.Contains("i.[FechaConsumida] IS NOT NULL", control.Sql);
        Assert.Contains("THROW 51001", control.Sql);
        var borrado = Assert.IsType<DropTableOperation>(migracion.UpOperations[1]);
        Assert.Equal("IdentidadesExternas", borrado.Name);
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz != null && !File.Exists(Path.Combine(raiz.FullName, "MecaniCar360.csproj")))
            raiz = raiz.Parent;
        Assert.NotNull(raiz);
        var script = File.ReadAllText(Path.Combine(raiz.FullName, "scripts",
            "20261211235813_RetirarIdentidadesExternasGoogle.sql")).ReplaceLineEndings();
        var antesDeBorrar = script.Split("DROP TABLE [IdentidadesExternas];");
        Assert.Equal(2, antesDeBorrar.Length);
        Assert.Contains(control.Sql.ReplaceLineEndings(), antesDeBorrar[0]);
        Assert.DoesNotContain("GO", antesDeBorrar[0].Split(Environment.NewLine));
        var tabla = Assert.Single(migracion.DownOperations.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateTableOperation>());
        Assert.Equal("IdentidadesExternas", tabla.Name);
        Assert.Single(tabla.ForeignKeys);
        Assert.Equal("Usuarios", tabla.ForeignKeys[0].PrincipalTable);
        Assert.Equal(2, migracion.DownOperations.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.CreateIndexOperation>().Count());
        Assert.DoesNotContain(migracion.DownOperations, o => o is Microsoft.EntityFrameworkCore.Migrations.Operations.InsertDataOperation);
    }

    [Fact]
    public void Modelo_SinIdentidadesExternas_ConservaInvitacionesCredencialesYQuinceConjuntos()
    {
        using var db = new MecaniCar360.Data.MecaniCarContext(
            new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<MecaniCar360.Data.MecaniCarContext>()
                .UseSqlServer("Server=127.0.0.1,1;Database=SoloModelo;Integrated Security=True").Options);
        Assert.Null(db.Model.FindEntityType("MecaniCar360.Models.IdentidadExterna"));
        Assert.NotNull(db.Model.FindEntityType(typeof(MecaniCar360.Models.InvitacionCliente)));
        Assert.NotNull(db.Model.FindEntityType(typeof(MecaniCar360.Models.EnlacePasswordCliente)));
        Assert.NotNull(db.Model.FindEntityType(typeof(MecaniCar360.Models.Usuario))!.FindProperty("PasswordHash"));
        Assert.Equal(19, MecaniCar360.Data.Integridad.RegistroEntidadesProtegidas.Todas.Count);
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }
}
