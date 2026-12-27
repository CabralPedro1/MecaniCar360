using System.Text.RegularExpressions;
using MecaniCar360.Models;
using MecaniCar360.Services;
using Xunit;

namespace MecaniCar360.Tests;

public class ConfirmacionesYAvisosTests
{
    [Fact]
    public void CambioDeServicio_RegistraElValorAnteriorYElNuevo()
    {
        var antes = new Servicio { Nombre = "Frenos", Precio = 45000m };
        Assert.Null(CatalogoServiciosService.DescribirCambios(antes, new Servicio { Nombre = "Frenos", Precio = 45000.00m }));
        Assert.Equal("«Frenos»: precio $ 45.000,00 → $ 52.500,50.",
            CatalogoServiciosService.DescribirCambios(antes, new Servicio { Nombre = "Frenos", Precio = 52500.50m }));
        Assert.Equal("«Frenos delanteros»: nombre «Frenos» → «Frenos delanteros»; descripción «sin descripción» → «Incluye pastillas».",
            CatalogoServiciosService.DescribirCambios(antes, new Servicio { Nombre = "Frenos delanteros", Descripcion = "Incluye pastillas", Precio = 45000m }));
        // El peor caso entra en la columna de auditoría (2000).
        var largo = new Servicio { Nombre = new string('a', 120), Descripcion = new string('b', 300), Precio = 999_999_999.99m };
        Assert.True(CatalogoServiciosService.DescribirCambios(largo, new Servicio { Nombre = new string('c', 120), Descripcion = new string('d', 300), Precio = 1m })!.Length <= 2000);
    }

    [Theory]
    [InlineData(15, 30, "desde 15 minutos antes", "hasta 30 minutos después")]
    [InlineData(0, 1, "desde la hora elegida", "hasta 1 minuto después")]
    [InlineData(15, 0, "desde 15 minutos antes", "Si llega tarde pierde el turno")]
    public void AvisoDeLlegada_UsaLaConfiguracionVigente(int anticipo, int tolerancia, string antes, string despues)
    {
        var aviso = new ReglasLlegada(anticipo, tolerancia).Aviso();
        Assert.Contains(antes, aviso);
        Assert.Contains(despues, aviso);
    }

    // Toda acción que elimina, cancela, reprograma, da de baja o no se puede deshacer declara su confirmación.
    [Theory]
    [InlineData("Turno/Detalle", "Cancelar", "ClienteAusente", "Reprogramar")]
    [InlineData("PortalCliente/Turno", "CancelarTurno", "ReprogramarTurno")]
    [InlineData("Presupuesto/Detalle", "EliminarItem")]
    [InlineData("Presupuesto/Propio", "Aprobar", "Rechazar")]
    [InlineData("OrdenTrabajo/Detalle", "Entregar", "Emitir")]
    [InlineData("OrdenTrabajo/Cerrar", "Cerrar")]
    [InlineData("Factura/Detalle", "Entregar", "Anular", "AnularPago")]
    [InlineData("Factura/RegistrarPago", "RegistrarPago")]
    [InlineData("OrdenCompra/Detalle", "QuitarItem", "Confirmar", "Anular")]
    [InlineData("Garantia/Detalle", "Anular")]
    [InlineData("Stock/AdministrarProveedores", "EliminarProveedor")]
    [InlineData("Persona/AdministrarRoles", "QuitarRol")]
    [InlineData("Persona/Index", "Desactivar")]
    [InlineData("PermisosIndividuales/Index", "Restablecer")]
    [InlineData("Usuario/Index", "CambiarEstado")]
    [InlineData("Servicio/Index", "CambiarEstado")]
    [InlineData("Vehiculo/Detalle", "CambiarEstado")]
    [InlineData("Rol/Index", "CambiarEstado")]
    [InlineData("Stock/Index", "CambiarEstado")]
    [InlineData("Proveedor/Index", "CambiarEstado")]
    [InlineData("Categoria/Index", "CambiarEstado")]
    [InlineData("Marca/Index", "CambiarEstado")]
    [InlineData("Marca/Detalle", "CambiarEstado")]
    [InlineData("Modelo/Index", "CambiarEstado")]
    [InlineData("Modelo/Detalle", "CambiarEstado")]
    public void AccionesCriticas_PidenConfirmacion(string vista, params string[] acciones)
    {
        var html = File.ReadAllText(Path.Combine(Raiz(), "Views", vista + ".cshtml"));
        foreach (var accion in acciones)
        {
            var formularios = Regex.Matches(html, "<form\\b[^>]*asp-action=\"" + accion + "\"[^\\n]*");
            Assert.NotEmpty(formularios);
            Assert.All(formularios, f => Assert.Contains("data-confirmar=", html.Substring(f.Index, html.IndexOf("</form>", f.Index, StringComparison.Ordinal) - f.Index)));
        }
        Assert.DoesNotContain("return confirm(", html);
    }

    private static string Raiz()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "MecaniCar360.csproj"))) d = d.Parent;
        return d!.FullName;
    }
}
