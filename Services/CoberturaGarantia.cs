using MecaniCar360.Data;
using MecaniCar360.Models;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services;

public sealed record ItemCubierto(int GarantiaItemId, string Descripcion, DateTime Hasta);
public sealed record GarantiaVigente(int Id, int VehiculoId, int OrdenTrabajoId, IReadOnlyList<ItemCubierto> Items);

/// Uso de una garantía en un ingreso nuevo. La cobertura se mide el día en que el vehículo ingresa:
/// que la reparación demore no le hace perder la garantía al cliente.
public sealed class CoberturaGarantia(MecaniCarContext db)
{
    public static List<ItemCubierto> ItemsVigentes(Garantia garantia, DateTime fecha)
    {
        if (!garantia.Activa || fecha < garantia.FechaInicio) return [];
        return garantia.Items.Where(i => i.MesesGarantia is >= 1 and <= 120)
            .Select(i => new ItemCubierto(i.Id, i.FacturaItem.Descripcion, garantia.FechaInicio.AddMonths(i.MesesGarantia)))
            .Where(i => fecha <= i.Hasta).OrderBy(i => i.Descripcion).ToList();
    }

    public async Task<List<GarantiaVigente>> VigentesAsync(IReadOnlyCollection<int> vehiculos, DateTime fecha)
    {
        if (vehiculos.Count == 0) return [];
        var garantias = await db.Garantias.AsNoTracking()
            .Where(g => g.Activa && vehiculos.Contains(g.OrdenTrabajo.IngresoVehiculo.VehiculoId))
            .Include(g => g.Items).ThenInclude(i => i.FacturaItem)
            .Include(g => g.OrdenTrabajo).ThenInclude(o => o.IngresoVehiculo)
            .OrderByDescending(g => g.FechaInicio).ToListAsync();
        return garantias.Select(g => new GarantiaVigente(g.Id, g.OrdenTrabajo.IngresoVehiculo.VehiculoId, g.OrdenTrabajoId, ItemsVigentes(g, fecha)))
            .Where(g => g.Items.Count > 0).ToList();
    }

    /// Lo que la garantía elegida al ingreso cubre en esa orden. Null si la orden no se ingresó por garantía.
    public async Task<GarantiaVigente?> DeLaOrdenAsync(int ordenId)
    {
        var ingreso = await db.IngresosVehiculo.AsNoTracking().Where(i => i.OrdenTrabajo!.Id == ordenId && i.GarantiaAplicadaId != null)
            .Select(i => new { i.GarantiaAplicadaId, i.FechaIngreso, i.VehiculoId }).FirstOrDefaultAsync();
        if (ingreso == null) return null;
        var garantia = await db.Garantias.AsNoTracking().Include(g => g.Items).ThenInclude(i => i.FacturaItem)
            .FirstAsync(g => g.Id == ingreso.GarantiaAplicadaId);
        return new GarantiaVigente(garantia.Id, ingreso.VehiculoId, garantia.OrdenTrabajoId, ItemsVigentes(garantia, ingreso.FechaIngreso));
    }

    public static string Concepto(string descripcion, int garantiaId) => $"{descripcion.Trim()} (cubierto por la garantía #{garantiaId})";

    public static bool Cubre(GarantiaVigente garantia, string? servicio) => servicio != null &&
        garantia.Items.Any(i => string.Equals(i.Descripcion.Trim(), servicio.Trim(), StringComparison.OrdinalIgnoreCase));
}
