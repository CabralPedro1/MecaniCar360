using System.ComponentModel.DataAnnotations;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using MecaniCar360.Models.ViewModels;
using Microsoft.EntityFrameworkCore;
namespace MecaniCar360.Services;

public sealed class ReportesService(MecaniCarContext db, PermisoService permisos)
{
    public async Task<ServiceResult<ReportesViewModel>> ObtenerAsync(ReporteFiltro filtro, int actor)
    {
        if (!await permisos.TienePermisoAsync(actor, "REPORTES_VER"))
            return ServiceResult<ReportesViewModel>.Error("Acceso denegado.");
        var errores = new List<ValidationResult>();
        if (!Validator.TryValidateObject(filtro, new ValidationContext(filtro), errores, true))
            return ServiceResult<ReportesViewModel>.Error("Indique fechas válidas, ordenadas y un período de hasta 367 días.");
        var desde = filtro.Desde!.Value.Date;
        var fin = filtro.Hasta!.Value.Date.AddDays(1);
        // Cohorte por ingreso de OT; estados y avance son actuales, no una reconstrucción al cierre.
        var ordenes = db.OrdenesTrabajo.AsNoTracking().Where(o => o.FechaInicio >= desde && o.FechaInicio < fin);
        var grupos = await ordenes.GroupBy(o => o.EstadoActual).Select(g => new { Estado = g.Key, Cantidad = g.Count() }).ToListAsync();
        var m = new ReportesViewModel {
            Filtro = new ReporteFiltro { Desde = desde, Hasta = fin.AddDays(-1) },
            Ingresadas = grupos.Sum(g => g.Cantidad),
            Finalizadas = await ordenes.CountAsync(o => o.FechaFin != null),
            Entregadas = grupos.Where(g => g.Estado == EstadoOrden.Entregado).Sum(g => g.Cantidad),
            EnReparacion = grupos.Where(g => g.Estado == EstadoOrden.EnReparacion).Sum(g => g.Cantidad),
            Rechazadas = grupos.Where(g => g.Estado == EstadoOrden.Rechazado).Sum(g => g.Cantidad),
            Estados = Enum.GetValues<EstadoOrden>().Select(e => new ReporteEstado(e, grupos.Where(g => g.Estado == e).Sum(g => g.Cantidad))).ToList()
        };
        var facturas = db.Facturas.AsNoTracking().Where(f => (f.Estado == EstadoFactura.Emitida || f.Estado == EstadoFactura.Pagada) && f.FechaEmision >= desde && f.FechaEmision < fin);
        m.Facturas = await facturas.CountAsync();
        m.Facturado = await facturas.SumAsync(f => (decimal?)f.Total) ?? 0;
        // Cobros por fecha de pago, incluso de facturas emitidas fuera del período.
        m.Cobrado = await db.Pagos.Where(p => p.Estado == EstadoPago.Pagado && (p.Factura.Estado == EstadoFactura.Emitida || p.Factura.Estado == EstadoFactura.Pagada) &&
            p.FechaPago >= desde && p.FechaPago < fin).SumAsync(p => (decimal?)p.Monto) ?? 0;
        var pagos = db.Pagos.Where(p => p.Estado == EstadoPago.Pagado).GroupBy(p => p.FacturaId)
            .Select(g => new { Id = g.Key, Total = g.Sum(p => p.Monto) });
        var saldos = from f in facturas join p in pagos on f.Id equals p.Id into gp
                     from p in gp.DefaultIfEmpty() select f.Total - ((decimal?)p.Total ?? 0);
        m.Saldo = await saldos.Where(s => s > 0).SumAsync(s => (decimal?)s) ?? 0;
        // Última versión aprobada de trabajos finalizados en el período; no sumar versiones anteriores.
        var versiones = db.PresupuestoVersiones.AsNoTracking().Where(v =>
            v.Decision == EstadoPresupuestoVersion.Aprobado && v.Presupuesto.Estado == EstadoPresupuesto.Aprobado &&
            v.Presupuesto.OrdenTrabajo.FechaFin >= desde && v.Presupuesto.OrdenTrabajo.FechaFin < fin &&
            (v.Presupuesto.OrdenTrabajo.EstadoActual == EstadoOrden.Finalizado || v.Presupuesto.OrdenTrabajo.EstadoActual == EstadoOrden.Entregado) &&
            !db.PresupuestoVersiones.Any(n => n.PresupuestoId == v.PresupuestoId && n.NumeroVersion > v.NumeroVersion));
        var conceptos = await versiones.SelectMany(v => v.Items).Where(i => i.RepuestoId == null)
            .GroupBy(i => i.Descripcion).Select(g => new { Descripcion = g.Key, Cantidad = g.Sum(i => i.Cantidad), Importe = g.Sum(i => i.Cantidad * i.PrecioUnitario) })
            .OrderByDescending(c => c.Cantidad).ThenBy(c => c.Descripcion).ToListAsync();
        m.Conceptos = conceptos.Select(c => new ReporteConcepto(c.Descripcion, c.Cantidad, c.Importe)).ToList();
        var cantidad = m.Conceptos.Sum(c => c.Cantidad);
        foreach (var c in m.Conceptos) c.Porcentaje = cantidad == 0 ? 0 : 100m * c.Cantidad / cantidad;
        await CompletarIndicadoresAsync(m, ordenes, facturas, desde, fin);
        return ServiceResult<ReportesViewModel>.Ok(m);
    }

    // Indicadores ampliados: sólo lecturas agregadas sobre las mismas consultas base del reporte.
    private async Task CompletarIndicadoresAsync(ReportesViewModel m, IQueryable<Models.OrdenTrabajo> ordenes,
        IQueryable<Models.Factura> facturas, DateTime desde, DateTime fin)
    {
        // Evolución mensual (los meses de los extremos pueden estar incompletos si el período no los abarca).
        var ordenesMes = await ordenes.GroupBy(o => new { o.FechaInicio.Year, o.FechaInicio.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Cantidad = g.Count() }).ToListAsync();
        var facturadoMes = await facturas.GroupBy(f => new { f.FechaEmision.Year, f.FechaEmision.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Total = g.Sum(f => f.Total) }).ToListAsync();
        foreach (var mes in MesesDelPeriodo(desde, fin))
            m.Meses.Add(new ReporteMes(mes,
                ordenesMes.FirstOrDefault(x => x.Year == mes.Year && x.Month == mes.Month)?.Cantidad ?? 0,
                facturadoMes.FirstOrDefault(x => x.Year == mes.Year && x.Month == mes.Month)?.Total ?? 0));

        // Órdenes iniciadas y facturas del período, por mecánico asignado.
        var ordenesMecanico = await ordenes.GroupBy(o => o.MecanicoId).Select(g => new { Id = g.Key, Cantidad = g.Count() }).ToListAsync();
        var facturasMecanico = await facturas.GroupBy(f => f.OrdenTrabajo.MecanicoId)
            .Select(g => new { Id = g.Key, Cantidad = g.Count(), Total = g.Sum(f => f.Total) }).ToListAsync();
        var ids = ordenesMecanico.Select(x => x.Id).Concat(facturasMecanico.Select(x => x.Id)).Where(id => id != null).Select(id => id!.Value).Distinct().ToList();
        var nombres = await db.Personas.AsNoTracking().Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.Nombre, p.Apellido }).ToListAsync();
        string Nombre(int? id) => id == null ? "Sin asignar"
            : nombres.Where(p => p.Id == id).Select(p => $"{p.Nombre} {p.Apellido}".Trim()).FirstOrDefault(n => n.Length > 0) ?? $"Persona #{id}";
        m.Mecanicos = ordenesMecanico.Select(x => x.Id).Concat(facturasMecanico.Select(x => x.Id)).Distinct()
            .Select(id => new ReporteMecanico(Nombre(id), ordenesMecanico.FirstOrDefault(x => x.Id == id)?.Cantidad ?? 0,
                facturasMecanico.FirstOrDefault(x => x.Id == id)?.Cantidad ?? 0, facturasMecanico.FirstOrDefault(x => x.Id == id)?.Total ?? 0))
            .OrderByDescending(x => x.Facturado).ThenByDescending(x => x.Ordenes).ThenBy(x => x.Nombre).ToList();

        // Tiempo de reparación: de inicio a fin registrado, sólo órdenes del período con finalización.
        var conFin = ordenes.Where(o => o.FechaFin != null && o.FechaFin >= o.FechaInicio);
        m.OrdenesConFinalizacion = await conFin.CountAsync();
        var minutos = await conFin.AverageAsync(o => (double?)EF.Functions.DateDiffMinute(o.FechaInicio, o.FechaFin));
        m.PromedioReparacionDias = minutos == null ? null : (decimal)minutos.Value / 1440m;

        // El cierre anticipado declara lo realmente utilizado; el circuito normal usa los egresos de aprobación
        // netos de reintegros, excluyendo consumibles del diagnóstico. Las fuentes son excluyentes.
        var declarados = await ConsumosDeCierres(db.CierreOrdenMateriales.AsNoTracking(), desde, fin).ToListAsync();
        var normales = await ConsumosDeMovimientos(db.MovimientosStock.AsNoTracking(), desde, fin).ToListAsync();
        m.RepuestosUsados = ResumirConsumos(declarados.Concat(normales));

        // Stock crítico: situación actual (no depende del período).
        var criticos = db.Repuestos.AsNoTracking().Where(r => r.Activo && r.StockActual <= r.StockMinimo);
        m.TotalStockCritico = await criticos.CountAsync();
        m.StockCritico = await criticos.OrderBy(r => r.StockActual - r.StockMinimo).ThenBy(r => r.Nombre).Take(10)
            .Select(r => new ReporteStockCritico(r.Nombre, r.StockActual, r.StockMinimo)).ToListAsync();

        // Turnos del período por estado.
        var turnos = await db.Turnos.AsNoTracking().Where(t => t.FechaInicio >= desde && t.FechaInicio < fin)
            .GroupBy(t => t.Estado).Select(g => new { Estado = g.Key, Cantidad = g.Count() }).ToListAsync();
        m.Turnos = Enum.GetValues<EstadoTurno>().Select(e => new ReporteTurnoEstado(e, turnos.Where(t => t.Estado == e).Sum(t => t.Cantidad))).ToList();

        // Período anterior de igual duración; se omite si retrocede más allá del rango de fechas admitido.
        var dias = (int)(fin - desde).TotalDays;
        if (desde > DateTime.MinValue.AddDays(dias + 1))
        {
            var desdeAnterior = desde.AddDays(-dias);
            var ordenesAnteriores = db.OrdenesTrabajo.AsNoTracking().Where(o => o.FechaInicio >= desdeAnterior && o.FechaInicio < desde);
            var facturasAnteriores = db.Facturas.AsNoTracking().Where(f => (f.Estado == EstadoFactura.Emitida || f.Estado == EstadoFactura.Pagada) &&
                f.FechaEmision >= desdeAnterior && f.FechaEmision < desde);
            var cobradoAnterior = await db.Pagos.Where(p => p.Estado == EstadoPago.Pagado && (p.Factura.Estado == EstadoFactura.Emitida || p.Factura.Estado == EstadoFactura.Pagada) &&
                p.FechaPago >= desdeAnterior && p.FechaPago < desde).SumAsync(p => (decimal?)p.Monto) ?? 0;
            m.Anterior = new ReporteAnterior(desdeAnterior, desde.AddDays(-1), await ordenesAnteriores.CountAsync(),
                await ordenesAnteriores.CountAsync(o => o.EstadoActual == EstadoOrden.Entregado), await facturasAnteriores.CountAsync(),
                await facturasAnteriores.SumAsync(f => (decimal?)f.Total) ?? 0, cobradoAnterior);
        }
    }

    // fin es exclusivo; se evita sumar un mes luego de diciembre de 9999.
    public static IEnumerable<DateTime> MesesDelPeriodo(DateTime desde, DateTime fin)
    {
        if (desde >= fin) yield break;
        var ultimo = fin.AddDays(-1);
        for (var mes = new DateTime(desde.Year, desde.Month, 1); mes < fin; mes = mes.AddMonths(1))
        {
            yield return mes;
            if (mes.Year == ultimo.Year && mes.Month == ultimo.Month) yield break;
        }
    }

    public sealed record ConsumoRepuesto(int RepuestoId, string Nombre, long Cantidad);

    // Un cierre anticipado no registra FechaFin en la orden (CierreOrdenService): el período se toma de la fecha del cierre.
    public static IQueryable<ConsumoRepuesto> ConsumosDeCierres(IQueryable<CierreOrdenMaterial> materiales, DateTime desde, DateTime fin) =>
        materiales.Where(m => m.CantidadUtilizada > 0 &&
            m.CierreOrden.Fecha >= desde && m.CierreOrden.Fecha < fin &&
            (m.CierreOrden.OrdenTrabajo.EstadoActual == EstadoOrden.Finalizado || m.CierreOrden.OrdenTrabajo.EstadoActual == EstadoOrden.Entregado))
            .GroupBy(m => new { m.RepuestoId, m.Repuesto.Nombre })
            .Select(g => new ConsumoRepuesto(g.Key.RepuestoId, g.Key.Nombre, g.Sum(m => (long)m.CantidadUtilizada)));

    public static IQueryable<ConsumoRepuesto> ConsumosDeMovimientos(IQueryable<MovimientoStock> movimientos, DateTime desde, DateTime fin) =>
        movimientos.Where(StockService.EsMaterialDeReparacion)
            .Where(m => m.OrdenTrabajo != null && m.OrdenTrabajo.Cierre == null &&
                m.OrdenTrabajo.FechaFin >= desde && m.OrdenTrabajo.FechaFin < fin &&
                (m.OrdenTrabajo.EstadoActual == EstadoOrden.Finalizado || m.OrdenTrabajo.EstadoActual == EstadoOrden.Entregado))
            .GroupBy(m => new { m.RepuestoId, m.Repuesto.Nombre })
            .Select(g => new ConsumoRepuesto(g.Key.RepuestoId, g.Key.Nombre, -g.Sum(m => (long)m.Cantidad)));

    public static List<ReporteRepuesto> ResumirConsumos(IEnumerable<ConsumoRepuesto> consumos) =>
        consumos.GroupBy(c => new { c.RepuestoId, c.Nombre })
            .Select(g => new ReporteRepuesto(g.Key.Nombre, g.Sum(c => c.Cantidad)))
            .Where(c => c.Cantidad > 0)
            .OrderByDescending(c => c.Cantidad).ThenBy(c => c.Nombre).Take(10).ToList();

}
