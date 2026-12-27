using System.Globalization;
using System.Reflection;
using MecaniCar360.Data;
using MecaniCar360.Data.Integridad;
using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using MecaniCar360.Services;
using MecaniCar360.Patterns.Strategy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace MecaniCar360.Tests;

/// <summary>
/// Regresiones de los defectos detectados en la revisión de la PR #1.
///
/// La mayoría ejecuta la regla corregida (estado inicial de la factura, vuelto según el
/// método de pago, validación de importes y de descuentos, stock resultante, vínculo
/// proveedor-repuesto, cobro que habilita garantía). Algunas no pueden hacerlo porque lo que
/// fijan es un invariante del código, del marcado o de un script, no un comportamiento:
/// que no reaparezca <c>DateTime.Now</c> en las compras, que el servicio de configuración
/// no vuelva a fijar la clave, que la confirmación siga revalidando, que ningún formulario
/// de importes vuelva a usar <c>input type="number"</c>, y que la evidencia de concurrencia
/// no vuelva a poder declarar éxito sin haber creado órdenes; también se preservan las guardas de estados admitidos de facturación. Esas van marcadas como
/// guardas y no pretenden ser otra cosa.
/// </summary>
public class ComprasDescuentosYNegocioRegresionTests
{
    [Fact]
    public void EstadoFactura_ConservaValoresPersistidosYSoloAdmiteTresEstados()
    {
        Assert.Equal(new[] { EstadoFactura.Emitida, EstadoFactura.Pagada, EstadoFactura.Anulada }, Enum.GetValues<EstadoFactura>());
        Assert.Equal(0, (int)EstadoFactura.Emitida);
        Assert.Equal(1, (int)EstadoFactura.Pagada);
        Assert.Equal(EstadoFactura.Emitida, new Factura().Estado);
        Assert.Equal(2, (int)EstadoFactura.Anulada);
        Assert.False(Enum.IsDefined((EstadoFactura)3));
        Assert.False(Enum.IsDefined((EstadoFactura)(-1)));
        Assert.False(Enum.IsDefined((EstadoFactura)99));
    }

    [Fact]
    public void Facturacion_EstadosDesconocidosNoSeCobranNiSeIncluyenEnIndicadores_GuardaDeCodigo()
    {
        // Guarda estática, no ejecución SQL: preserva el rechazo previo a calcular/cobrar
        // y las listas positivas traducibles de los indicadores y cobros asociados.
        var factura = File.ReadAllText(RutaDelProyecto("Services/FacturaService.cs"));
        var guard = factura.IndexOf("if (!Enum.IsDefined(factura.Estado))", StringComparison.Ordinal);
        Assert.True(guard >= 0);
        Assert.True(guard < factura.IndexOf("var pagado =", StringComparison.Ordinal));
        foreach (var archivo in new[] { "DashboardService.cs", "ReportesService.cs" })
        {
            var texto = File.ReadAllText(RutaDelProyecto("Services/" + archivo));
            Assert.Contains("f.Estado == EstadoFactura.Emitida || f.Estado == EstadoFactura.Pagada", texto);
        }
        var reporte = File.ReadAllText(RutaDelProyecto("Services/ReportesService.cs"));
        Assert.Contains("p.Factura.Estado == EstadoFactura.Emitida || p.Factura.Estado == EstadoFactura.Pagada", reporte);
    }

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

    [Theory]
    [InlineData("0", EstadoFactura.Pagada)]      // descuento del 100 %: nada que cobrar
    [InlineData("-5", EstadoFactura.Pagada)]     // defensivo: tampoco deja un saldo negativo abierto
    [InlineData("0.01", EstadoFactura.Emitida)]
    [InlineData("1500", EstadoFactura.Emitida)]
    public void FacturaSinSaldo_NaceSaldada(string totalTexto, EstadoFactura esperado)
    {
        // Los decimales van como texto: un literal de xUnit llega como double y 0.01 se
        // convierte a decimal con ruido de coma flotante.
        var total = decimal.Parse(totalTexto, CultureInfo.InvariantCulture);
        // Si una factura en cero quedara "Emitida" no habría forma de saldarla (un pago de 0 se
        // rechaza) y la entrega del vehículo, que exige la factura pagada, quedaría trabada.
        var estadoInicial = typeof(FacturaService).GetMethod("EstadoInicial",
            BindingFlags.NonPublic | BindingFlags.Static)!;

        Assert.Equal(esperado, (EstadoFactura)estadoInicial.Invoke(null, new object[] { total })!);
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
            var ahora = Assert.Single(RegistroEntidadesProtegidas.Todas, e => e.Tabla == antes.Tabla);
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

    // --- GUARDAS de código/marcado (no son pruebas de comportamiento) ----------------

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

    [Theory]
    [InlineData(MetodoPago.Efectivo, "1000", "2000", "2000")]        // entrega de más: hay vuelto
    [InlineData(MetodoPago.Efectivo, "1000", "0", "1000")]           // no declara: abona lo justo
    [InlineData(MetodoPago.TarjetaCredito, "1000", "2000", "1000")]  // se debita el importe exacto
    [InlineData(MetodoPago.TarjetaDebito, "1000", "2000", "1000")]
    [InlineData(MetodoPago.Transferencia, "1000", "2000", "1000")]
    public void Pago_ElVueltoEsSoloEnEfectivo(MetodoPago metodo, string montoTexto, string pagaConTexto, string esperadoTexto)
    {
        decimal D(string t) => decimal.Parse(t, CultureInfo.InvariantCulture);
        decimal monto = D(montoTexto), pagaCon = D(pagaConTexto), esperado = D(esperadoTexto);
        var importeAbonado = typeof(FacturaService).GetMethod("ImporteAbonado",
            BindingFlags.NonPublic | BindingFlags.Static)!;
        var admiteVuelto = typeof(FacturaService).GetMethod("AdmiteVuelto",
            BindingFlags.NonPublic | BindingFlags.Static)!;

        Assert.Equal(esperado, (decimal)importeAbonado.Invoke(null, new object[] { metodo, monto, pagaCon })!);
        Assert.Equal(metodo == MetodoPago.Efectivo,
            (bool)admiteVuelto.Invoke(null, new object[] { metodo })!);
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    [InlineData("10.555", false)]     // mas de dos decimales: se truncaria en silencio
    [InlineData("0.01", true)]
    [InlineData("9500", true)]
    public void AgregarItem_ValidaPrecision(string importeTexto, bool esperado)
    {
        var importe = decimal.Parse(importeTexto, CultureInfo.InvariantCulture);
        var importeValido = typeof(OrdenCompraService).GetMethod("ImporteValido",
            BindingFlags.NonPublic | BindingFlags.Static)!;

        Assert.Equal(esperado, (bool)importeValido.Invoke(null, new object[] { importe })!);
    }

    [Theory]
    [InlineData(0, new[] { 12 }, 12, true)]
    [InlineData(99_999_990, new[] { 10 }, 100_000_000, true)]        // justo en el techo
    [InlineData(99_999_990, new[] { 11 }, 100_000_001, false)]       // un paso mas: rechaza
    [InlineData(0, new[] { 2_000_000_000 }, 2_000_000_000, false)]   // lo que desbordaba antes
    [InlineData(2_000_000_000, new[] { 2_000_000_000 }, 4_000_000_000L, false)] // suma que desborda int
    public void Compras_ElStockResultanteNoDesborda(int stockActual, int[] cantidades, long resultanteEsperado, bool admitido)
    {
        // El tope por renglon no alcanza: lo que puede desbordar es el stock RESULTANTE, que
        // suma lo que ya habia mas todos los renglones de la orden.
        var stockResultante = typeof(OrdenCompraService).GetMethod("StockResultante",
            BindingFlags.NonPublic | BindingFlags.Static)!;
        var admitidoM = typeof(OrdenCompraService).GetMethod("StockResultanteAdmitido",
            BindingFlags.NonPublic | BindingFlags.Static)!;

        var resultante = (long)stockResultante.Invoke(null, new object[] { stockActual, cantidades })!;
        Assert.Equal(resultanteEsperado, resultante);
        Assert.Equal(admitido, (bool)admitidoM.Invoke(null, new object[] { resultante })!);
    }

    // --- Segunda revisión: importes del circuito de facturación ---------------------

    [Theory]
    // Sin descuento normaliza a cero: lo guardado es lo aplicado, no lo que haya quedado
    // escrito en el campo "Valor" cuando la selección lo volvió irrelevante.
    [InlineData(TipoDescuento.SinDescuento, "0", "0")]
    [InlineData(TipoDescuento.SinDescuento, "500", "0")]
    [InlineData(TipoDescuento.Porcentual, "100", "100")]
    [InlineData(TipoDescuento.Porcentual, "10.01", "10.01")]
    [InlineData(TipoDescuento.Porcentual, "0", null)]           // no es un descuento
    [InlineData(TipoDescuento.Porcentual, "-5", null)]
    [InlineData(TipoDescuento.Porcentual, "100.01", null)]      // no hay más del 100 %
    [InlineData(TipoDescuento.Porcentual, "33.333", null)]      // la columna guarda 33.33
    [InlineData(TipoDescuento.Fijo, "1500.50", "1500.50")]
    [InlineData(TipoDescuento.Fijo, "10.555", null)]
    [InlineData(TipoDescuento.Fijo, "0", null)]
    [InlineData(TipoDescuento.Fijo, "10000000000000000", null)] // no entra en decimal(18,2)
    [InlineData((TipoDescuento)7, "10", null)]                  // fuera del enum: ni 500 ni descuento
    public void Descuento_SeValidaRangoYPrecisionAntesDeCalcular(
        TipoDescuento tipo, string valorTexto, string? esperadoTexto)
    {
        // Los decimales van como texto: un literal de xUnit llega como double.
        var valor = decimal.Parse(valorTexto, CultureInfo.InvariantCulture);
        var normalizar = typeof(FacturaService).GetMethod("DescuentoNormalizado",
            BindingFlags.NonPublic | BindingFlags.Static)!;

        var obtenido = (decimal?)normalizar.Invoke(null, new object[] { tipo, valor });

        if (esperadoTexto == null)
        {
            Assert.Null(obtenido);
            return;
        }
        var esperado = decimal.Parse(esperadoTexto, CultureInfo.InvariantCulture);
        Assert.Equal(esperado, obtenido);
        // Y el valor que se guarda reproduce el descuento que se aplicó: es el mismo.
        Assert.Equal(DescuentoStrategyFactory.Crear(tipo).CalcularDescuento(2000m, obtenido!.Value),
                     DescuentoStrategyFactory.Crear(tipo).CalcularDescuento(2000m, esperado));
    }

    [Theory]
    [InlineData("0", true)]            // no declara con cuánto abona
    [InlineData("1500", true)]
    [InlineData("1500.50", true)]
    [InlineData("-1", false)]
    [InlineData("100.001", false)]     // la columna guardaría 100.00 y el vuelto cambiaría
    [InlineData("10000000000000000", false)]
    public void PagaCon_SeValidaRangoYPrecision(string importeTexto, bool esperado)
    {
        var importe = decimal.Parse(importeTexto, CultureInfo.InvariantCulture);
        var importeDeCaja = typeof(FacturaService).GetMethod("ImporteDeCaja",
            BindingFlags.NonPublic | BindingFlags.Static)!;

        Assert.Equal(esperado, (bool)importeDeCaja.Invoke(null, new object[] { importe })!);
    }

    // --- Segunda revisión: garantía de una reparación bonificada al 100 % -----------

    [Theory]
    [InlineData(EstadoFactura.Pagada, "0", "0", true)]        // 100 % de descuento: corresponde
    [InlineData(EstadoFactura.Pagada, "1000", "1000", true)]
    [InlineData(EstadoFactura.Pagada, "1000", "400", false)]  // quedó saldo: no habilita
    [InlineData(EstadoFactura.Emitida, "1000", "1000", false)]
    [InlineData((EstadoFactura)2, "0", "0", false)] // valor histórico no admitido
    [InlineData((EstadoFactura)(-1), "0", "0", false)]
    [InlineData((EstadoFactura)99, "0", "0", false)]
    public void Garantia_NoDependeDelImporteSinoDeQueNoQuedeSaldo(
        EstadoFactura estado, string totalTexto, string pagadoTexto, bool esperado)
    {
        decimal D(string t) => decimal.Parse(t, CultureInfo.InvariantCulture);
        // Exigir Total > 0 dejaba sin garantía posible a la reparación bonificada, que se
        // entregó con los mismos repuestos y la misma mano de obra que una cobrada.
        var habilita = typeof(GarantiaService).GetMethod("CobroHabilitaGarantia",
            BindingFlags.NonPublic | BindingFlags.Static)!;

        Assert.Equal(esperado, (bool)habilita.Invoke(null,
            new object[] { estado, D(totalTexto), D(pagadoTexto) })!);
    }

    // --- Segunda revisión: vínculo proveedor-repuesto dado de baja -------------------

    [Fact]
    public void ConfirmarCompra_RechazaElVinculoDesvinculadoYAdmiteElInexistente()
    {
        var desvinculado = typeof(OrdenCompraService).GetMethod("VinculoDesvinculado",
            BindingFlags.NonPublic | BindingFlags.Static)!;
        ProveedorRepuesto? Primero(params ProveedorRepuesto[] v) =>
            (ProveedorRepuesto?)desvinculado.Invoke(null, new object[] { v });

        // Sin vínculos: la confirmación lo crea (primer ingreso de ese repuesto al proveedor).
        Assert.Null(Primero());
        Assert.Null(Primero(new ProveedorRepuesto { RepuestoId = 1, Activo = true }));
        // Dado de baja: desvincular es una decisión comercial y la compra no la revierte.
        var baja = Primero(new ProveedorRepuesto { RepuestoId = 1, Activo = true },
                           new ProveedorRepuesto { RepuestoId = 2, Activo = false });
        Assert.NotNull(baja);
        Assert.Equal(2, baja!.RepuestoId);
    }

    // --- Segunda revisión: la evidencia de concurrencia no puede dar falso positivo ---

    [Fact]
    public void ScriptDeConcurrencia_ExigeOrdenesNuevasYRespuestasEsperadas()
    {
        // GUARDA DE CÓDIGO, no de comportamiento: el script corre contra la aplicación
        // levantada. Fija que no vuelva a declarar éxito sin comprobar que se crearon
        // órdenes, que las respuestas fueron las esperadas y que la aplicación escribe en
        // la misma base que el script consulta.
        var script = File.ReadAllText(RutaDelProyecto(Path.Combine("scripts", "verificar-concurrencia-compras.ps1")));

        Assert.Contains("$creadas -ne $Simultaneas", script);
        Assert.Contains("RespuestasEsperadas", script);
        Assert.Contains("la aplicacion no escribe en la base", script);
        Assert.DoesNotContain("$ok1 = ($r.total -eq $r.distintos)", script);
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
