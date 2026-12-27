using System.Reflection;
using MecaniCar360.Attributes;
using MecaniCar360.Controllers;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.Enums;
using MecaniCar360.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MecaniCar360.Tests;

public class AnulacionesYGarantiaTests
{
    private static readonly DateTime Entrega = new(2026, 6, 10, 12, 0, 0);

    private static Pago P(decimal monto, EstadoPago estado = EstadoPago.Pagado) => new() { Monto = monto, Estado = estado };

    [Fact]
    public void AlAnularUnPago_LaFacturaVuelveATenerSaldo()
    {
        Assert.Equal(EstadoFactura.Emitida, FacturaService.EstadoSegunPagos(100m, [P(100m, EstadoPago.Anulado)]));
        Assert.Equal(EstadoFactura.Emitida, FacturaService.EstadoSegunPagos(100m, [P(60m), P(40m, EstadoPago.Anulado)]));
        Assert.Equal(EstadoFactura.Pagada, FacturaService.EstadoSegunPagos(100m, [P(40m, EstadoPago.Anulado), P(100m)]));
        Assert.Equal(EstadoFactura.Pagada, FacturaService.EstadoSegunPagos(0m, []));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("   ab   ", false)]
    [InlineData("Era transferencia", true)]
    public void Anular_ExigeMotivo(string? motivo, bool valido)
    {
        Assert.Equal(valido, FacturaService.MotivoInvalido(motivo) == null);
        Assert.NotNull(FacturaService.MotivoInvalido(new string('x', 501)));
    }

    [Theory]
    [InlineData(nameof(FacturaController.Anular))]
    [InlineData(nameof(FacturaController.AnularPago))]
    public void Anular_SoloPorPostYConPermisoReservado(string accion)
    {
        var m = typeof(FacturaController).GetMethod(accion)!;
        Assert.NotNull(m.GetCustomAttribute<HttpPostAttribute>());
        Assert.NotNull(m.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        Assert.Single(m.GetCustomAttributes<PermisoAttribute>());
        Assert.Equal(CategoriaPatente.Reservada, PoliticaPermisosIndividuales.Clase(FacturaService.PatenteAnular)!.Categoria);
    }

    // Lo anulado no debe contar como factura de la orden ni sumar en saldos y reportes, salvo que se pida expresamente.
    [Fact]
    public void LasFacturasAnuladas_QuedanFueraDeLasConsultas()
    {
        using var db = new MecaniCarContext(new DbContextOptionsBuilder<MecaniCarContext>()
            .UseSqlServer("Server=not-used.invalid;Database=NeverOpened;Integrated Security=True").Options);
        Assert.Contains("[Estado] <> 2", db.Facturas.ToQueryString());
        Assert.Contains("[Estado] <> 2", db.OrdenesTrabajo.Include(o => o.Factura).ToQueryString());
        Assert.DoesNotContain("<> 2", db.Facturas.IgnoreQueryFilters().ToQueryString());
        var indice = db.Model.FindEntityType(typeof(Factura))!.GetIndexes().Single(i => i.Properties.Single().Name == nameof(Factura.OrdenTrabajoId));
        Assert.True(indice.IsUnique);
        Assert.Equal("[Estado] <> 2", indice.GetFilter());
        // Las consultas de cobertura se traducen a SQL.
        Assert.Contains("GarantiaAplicadaId", db.IngresosVehiculo.Where(i => i.OrdenTrabajo!.Id == 1 && i.GarantiaAplicadaId != null).ToQueryString());
    }

    private static Garantia Garantia(bool activa = true) => new()
    {
        Id = 4, FechaInicio = Entrega, FechaFin = Entrega.AddMonths(12), Activa = activa,
        Items =
        [
            new GarantiaItem { Id = 1, MesesGarantia = 3, FacturaItem = new FacturaItem { Descripcion = "Mano de obra" } },
            new GarantiaItem { Id = 2, MesesGarantia = 12, FacturaItem = new FacturaItem { Descripcion = "Pastillas de freno" } }
        ]
    };

    [Fact]
    public void Cobertura_CadaItemVenceSegunSusMeses()
    {
        Assert.Equal(new[] { 1, 2 }, CoberturaGarantia.ItemsVigentes(Garantia(), Entrega.AddMonths(3)).Select(i => i.GarantiaItemId).Order());
        Assert.Equal(2, Assert.Single(CoberturaGarantia.ItemsVigentes(Garantia(), Entrega.AddMonths(3).AddMinutes(1))).GarantiaItemId);
        Assert.Empty(CoberturaGarantia.ItemsVigentes(Garantia(), Entrega.AddMonths(13)));
        Assert.Empty(CoberturaGarantia.ItemsVigentes(Garantia(), Entrega.AddDays(-1)));
        Assert.Empty(CoberturaGarantia.ItemsVigentes(Garantia(activa: false), Entrega.AddDays(1)));
    }

    [Fact]
    public void ServicioPedido_SoloVaSinCargoSiEsLoCubierto()
    {
        var vigente = new GarantiaVigente(4, 1, 9, CoberturaGarantia.ItemsVigentes(Garantia(), Entrega.AddDays(1)));
        Assert.True(CoberturaGarantia.Cubre(vigente, " pastillas de FRENO "));
        Assert.False(CoberturaGarantia.Cubre(vigente, "Alineación"));
        Assert.False(CoberturaGarantia.Cubre(vigente, null));
        Assert.Equal("Cambio de pastillas (cubierto por la garantía #4)", CoberturaGarantia.Concepto(" Cambio de pastillas ", 4));
    }

    // Un servicio cubierto se aprueba al ingreso en cero, y sigue siendo el ítem que el cliente aceptó.
    [Fact]
    public void ServicioCubierto_GeneraPresupuestoAprobadoEnCero()
    {
        var turno = new Turno { Tipo = TipoTurno.Servicio, ServicioNombre = "Pastillas de freno", ServicioPrecio = 0m, ServicioAceptadoEl = Entrega, CreadoPorUsuarioId = 3 };
        var presupuesto = PresupuestoService.AprobadoPorAceptacion(new OrdenTrabajo { Id = 8 }, turno, 5, true)!;
        Assert.Equal(0m, presupuesto.Total);
        Assert.Equal(EstadoPresupuestoVersion.Aprobado, Assert.Single(presupuesto.Versiones).Decision);
        Assert.True(PresupuestoService.EsServicioAceptado(turno, Assert.Single(presupuesto.Items)));
    }
}
