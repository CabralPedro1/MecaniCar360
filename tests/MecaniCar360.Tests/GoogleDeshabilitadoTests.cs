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

public class GoogleDeshabilitadoTests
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
}
