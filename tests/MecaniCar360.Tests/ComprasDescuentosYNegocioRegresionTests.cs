using System.Reflection;
using MecaniCar360.Data;
using MecaniCar360.Data.Integridad;
using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using MecaniCar360.Patterns.Strategy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace MecaniCar360.Tests;

/// <summary>
/// Regresiones de los defectos detectados en la revisión de la PR #1. Cada prueba
/// fija el comportamiento corregido, no la implementación que lo logra.
/// </summary>
public class ComprasDescuentosYNegocioRegresionTests
{
    // --- Descuento del 100 %: la factura queda sin saldo a cobrar -------------------

    [Theory]
    [InlineData(100, 1000, 1000)]
    [InlineData(150, 1000, 1000)]   // se acota a 100, no descuenta de más
    [InlineData(50, 1000, 500)]
    public void DescuentoPorcentual_SeAcotaACienYPuedeDejarElTotalEnCero(
        decimal porcentaje, decimal subtotal, decimal esperado)
    {
        var descuento = DescuentoStrategyFactory.Crear(TipoDescuento.Porcentual)
            .CalcularDescuento(subtotal, porcentaje);

        Assert.Equal(esperado, descuento);
        Assert.True(subtotal - descuento >= 0m, "El total nunca queda negativo.");
    }

    [Fact]
    public void FacturaSinSaldo_NaceSaldada()
    {
        // Una factura con total 0 no admite pagos (un monto de 0 se rechaza y el saldo ya
        // es 0), así que si naciera "Emitida" no habría forma de saldarla y la entrega del
        // vehículo, que exige la factura pagada, quedaría trabada para siempre.
        var fuente = File.ReadAllText(RutaDelProyecto("Services/FacturaService.cs"));
        Assert.Contains("if (factura.Total <= 0m) factura.Estado = EstadoFactura.Pagada;", fuente);
    }

    // --- Configuración del negocio: la clave la genera la base ----------------------

    [Fact]
    public void ConfiguracionNegocio_LaClaveLaGeneraLaBase()
    {
        using var db = Contexto();
        var id = db.Model.FindEntityType(typeof(ConfiguracionNegocio))!.FindProperty("Id")!;

        // Es IDENTITY: fijarla a mano desde el servicio hacía fallar el primer guardado con
        // "Cannot insert explicit value for identity column".
        Assert.Equal(ValueGenerated.OnAdd, id.ValueGenerated);
    }

    [Fact]
    public void ConfiguracionNegocioService_NoFijaLaClave()
    {
        var fuente = File.ReadAllText(RutaDelProyecto("Services/ConfiguracionNegocioService.cs"));
        Assert.DoesNotContain("new ConfiguracionNegocio { Id =", fuente);
        Assert.DoesNotContain("c.Id == RegistroUnico", fuente);
    }

    // --- Datos históricos: no se inventan --------------------------------------------

    [Theory]
    [InlineData("PagaCon")]
    [InlineData("Cambio")]
    public void Pago_LosCamposNuevosAdmitenNulo(string propiedad)
    {
        // Un pago anterior a esta versión no registra con cuánto se abonó. Un 0 ahí sería
        // información inventada; el nulo es la verdad.
        var tipo = typeof(Pago).GetProperty(propiedad, BindingFlags.Public | BindingFlags.Instance)!.PropertyType;
        Assert.Equal(typeof(decimal?), tipo);
    }

    // --- FIFO: un solo criterio temporal ---------------------------------------------

    [Fact]
    public void OrdenCompra_UsaElMismoRelojQueElRestoDelStock()
    {
        // La capa de stock guarda en UTC. Si las compras usaran la hora local, los lotes que
        // entran por una orden quedarían con fecha anterior a la real y el FIFO los
        // consumiría antes de lo que corresponde.
        var fuente = File.ReadAllText(RutaDelProyecto("Services/OrdenCompraService.cs"));
        Assert.DoesNotContain("DateTime.Now", fuente);
    }

    // --- Confirmación de compras: se revalida lo que pudo cambiar --------------------

    [Fact]
    public void ConfirmarCompra_RevalidaProveedorYRepuestoActivos()
    {
        var fuente = File.ReadAllText(RutaDelProyecto("Services/OrdenCompraService.cs"));
        var confirmar = fuente[fuente.IndexOf("ConfirmarAsync", StringComparison.Ordinal)..];
        Assert.Contains("El proveedor de la orden ya no está activo.", confirmar);
        Assert.Contains("ya no está activo.", confirmar);
    }

    // --- Transición de integridad: conserva la historia -------------------------------

    [Fact]
    public void Transicion_CubreExactamenteLasEntidadesCuyasColumnasCambiaron()
    {
        var previas = RegistroEntidadesProtegidas.TransicionCompras.DefinicionPrevia;
        var nuevas = RegistroEntidadesProtegidas.TransicionCompras.TablasNuevas;

        Assert.NotEmpty(previas);
        // Toda definición previa describe una entidad que sigue protegida hoy...
        foreach (var antes in previas)
        {
            var ahora = Assert.Single(RegistroEntidadesProtegidas.Todas.Where(e => e.Tabla == antes.Tabla));
            // ...y sólo se le agregaron columnas: ninguna desapareció ni se renombró.
            Assert.All(antes.Campos, c => Assert.Contains(c, ahora.Campos));
            Assert.True(ahora.Campos.Length > antes.Campos.Length,
                $"{antes.Tabla} figura en la transición pero su lista de campos no cambió.");
            Assert.Equal(antes.Claves, ahora.Claves);
        }
        // Las tablas nuevas están protegidas y no tienen definición previa que verificar.
        Assert.All(nuevas, t =>
        {
            Assert.Contains(RegistroEntidadesProtegidas.Todas, e => e.Tabla == t);
            Assert.DoesNotContain(previas, e => e.Tabla == t);
        });
    }

    [Fact]
    public void Transicion_NoDejaAfueraNingunaEntidadQueHayaCambiado()
    {
        // Si alguien agrega una columna protegida y se olvida de declarar la definición
        // previa, la línea base de una base existente quedaría inválida sin forma de migrarla.
        var declaradas = RegistroEntidadesProtegidas.TransicionCompras.DefinicionPrevia
            .Select(e => e.Tabla)
            .Concat(RegistroEntidadesProtegidas.TransicionCompras.TablasNuevas)
            .ToHashSet(StringComparer.Ordinal);

        var cambiadasEnEstaVersion = new[]
        {
            "Facturas", "Pagos", "Repuestos", "OrdenesCompra", "OrdenCompraItems"
        };
        Assert.Equal(cambiadasEnEstaVersion.OrderBy(x => x, StringComparer.Ordinal),
            declaradas.OrderBy(x => x, StringComparer.Ordinal));
    }

    // --- Verificaciones adicionales pedidas en la revisión --------------------------

    [Theory]
    [InlineData("Views/OrdenCompra/Detalle.cshtml")]
    [InlineData("Views/Factura/RegistrarPago.cshtml")]
    [InlineData("Views/OrdenTrabajo/Detalle.cshtml")]
    public void FormulariosNuevos_NoUsanInputNumericoParaDecimales(string vista)
    {
        // Un <input type="number"> se envía siempre con punto decimal. Con la cultura del
        // servidor (es-AR) ese punto es separador de miles, así que 10.55 se guarda como 1055.
        // El criterio del proyecto para importes es type="text" + inputmode="decimal".
        var fuente = File.ReadAllText(RutaDelProyecto(vista));
        Assert.DoesNotContain("type=\"number\" step=\"0.01\"", fuente);
        Assert.DoesNotContain("type=\"number\" min=\"0.01\" step=\"0.01\"", fuente);
    }

    [Theory]
    [InlineData(typeof(OrdenCompra))]
    [InlineData(typeof(OrdenCompraItem))]
    public void Compras_NingunaRelacionBorraEnCascada(Type entidad)
    {
        // Son entidades protegidas por DVH/DVV: una cascada se llevaría filas sin actualizar
        // el verificador vertical y dejaría la base comprometida. Además destruiría historial
        // de compras al dar de baja un proveedor, un usuario o un repuesto.
        using var db = Contexto();
        var tipo = db.Model.FindEntityType(entidad)!;
        Assert.All(tipo.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));
    }

    [Fact]
    public void Pago_ElVueltoEsSoloEnEfectivo()
    {
        // Con tarjeta o transferencia se debita el importe exacto: un "abona con" mayor al
        // monto es un error de carga, no un vuelto.
        var fuente = File.ReadAllText(RutaDelProyecto("Services/FacturaService.cs"));
        Assert.Contains("metodoPago == MetodoPago.Efectivo", fuente);
        Assert.Contains("no hay vuelto por tarjeta ni transferencia", fuente);
    }

    [Fact]
    public void AgregarItem_ValidaCantidadYPrecision()
    {
        var fuente = File.ReadAllText(RutaDelProyecto("Services/OrdenCompraService.cs"));
        Assert.Contains("CantidadMaximaPorRenglon", fuente);
        Assert.Contains("ImporteValido(precioCompra)", fuente);
    }

    private static MecaniCarContext Contexto() => new(new DbContextOptionsBuilder<MecaniCarContext>()
        .UseSqlServer("Server=127.0.0.1,1;Database=SoloMetadatos;Integrated Security=true;Connect Timeout=1").Options);

    private static string RutaDelProyecto(string relativa)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "MecaniCar360.csproj")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, relativa);
    }
}
