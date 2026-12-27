using System.Data;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using MecaniCar360.Models.ViewModels;
using Microsoft.EntityFrameworkCore;
namespace MecaniCar360.Services;

public class CajaService(MecaniCarContext db, PermisoService permisos, AuditoriaService auditoria)
{
    private const decimal Maximo = 9999999999999999.99m;

    public async Task<ServiceResult<CajaViewModel>> ConsultarAsync(int actor, int pagina = 1)
    {
        if (!await permisos.TienePermisoAsync(actor, "PAGO_VER")) return ServiceResult<CajaViewModel>.Error("Acceso denegado.");
        var ultimo = await UltimoAsync();
        var desde = ultimo?.Hasta ?? DateTime.Today;
        var (medios, cantidad) = await TotalesAsync(desde, DateTime.Now);
        return ServiceResult<CajaViewModel>.Ok(new CajaViewModel
        {
            Desde = desde, Medios = medios, CantidadPagos = cantidad, FondoSugerido = ultimo?.FondoInicial ?? 0m,
            Cierres = await Pagina<CierreCaja>.CrearAsync(db.CierresCaja.AsNoTracking().Include(c => c.Usuario).OrderByDescending(c => c.Id), pagina)
        });
    }

    public async Task<ServiceResult> CerrarAsync(int actor, decimal fondoInicial, decimal contado, decimal totalVisto, string? observaciones)
    {
        if (!await permisos.TienePermisoAsync(actor, "PAGO_REGISTRAR")) return ServiceResult.Error("No tiene permiso para cerrar la caja.");
        if (!Importe(fondoInicial) || !Importe(contado)) return ServiceResult.Error("Ingrese importes desde cero, con hasta dos decimales.");
        observaciones = string.IsNullOrWhiteSpace(observaciones) ? null : observaciones.Trim();
        if (observaciones?.Length > 500) return ServiceResult.Error("Las observaciones admiten hasta 500 caracteres.");
        // Los pagos se registran en transacciones serializadas por el control de integridad: dentro de ésta no puede quedar
        // uno a medio guardar con fecha anterior al cierre.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var ultimo = await UltimoAsync();
            var desde = ultimo?.Hasta ?? DateTime.Today; var hasta = DateTime.Now;
            var (medios, cantidad) = await TotalesAsync(desde, hasta);
            decimal Neto(MetodoPago m) => medios.FirstOrDefault(x => x.Medio == m)?.Neto ?? 0m;
            var cierre = new CierreCaja
            {
                Desde = desde, Hasta = hasta, UsuarioId = actor, FondoInicial = fondoInicial, EfectivoContado = contado, Observaciones = observaciones,
                Efectivo = Neto(MetodoPago.Efectivo), TarjetaCredito = Neto(MetodoPago.TarjetaCredito),
                TarjetaDebito = Neto(MetodoPago.TarjetaDebito), Transferencia = Neto(MetodoPago.Transferencia)
            };
            if (cierre.Total != totalVisto) return ServiceResult.Error("Se registraron o anularon pagos mientras contaba. Revise los totales y vuelva a cerrar.");
            if (cierre.Diferencia != 0m && observaciones == null)
                return ServiceResult.Error($"Hay una diferencia de {cierre.Diferencia:C2} en efectivo. Explíquela en las observaciones.");
            db.CierresCaja.Add(cierre);
            await db.SaveChangesAsync();
            auditoria.RegistrarOperacion("CAJA_CERRADA", "CierreCaja", cierre.Id, actor, FormattableString.Invariant(
                $"Pagos: {cantidad}; total: {cierre.Total:0.00}; efectivo esperado: {cierre.EfectivoEsperado:0.00}; contado: {contado:0.00}; diferencia: {cierre.Diferencia:0.00}."));
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return ServiceResult.Ok(cierre.Diferencia == 0m ? "Caja cerrada sin diferencias." : $"Caja cerrada con una diferencia de {cierre.Diferencia:C2}.");
        }
        catch { await tx.RollbackAsync(); db.ChangeTracker.Clear(); throw; }
    }

    private Task<CierreCaja?> UltimoAsync() => db.CierresCaja.AsNoTracking().OrderByDescending(c => c.Id).FirstOrDefaultAsync();

    /// Cobrado: pagos del período que siguen vigentes. Devuelto: pagos de un cierre anterior que se anularon en éste,
    /// porque ese dinero ya se había contado y ahora salió de la caja.
    private async Task<(List<TotalMedio> Medios, int Cantidad)> TotalesAsync(DateTime desde, DateTime hasta)
    {
        var cobrado = await db.Pagos.AsNoTracking().Where(p => p.Estado == EstadoPago.Pagado && p.FechaPago > desde && p.FechaPago <= hasta)
            .GroupBy(p => p.MetodoPago).Select(g => new { Medio = g.Key, Total = g.Sum(p => p.Monto), N = g.Count() }).ToListAsync();
        var devuelto = await db.AnulacionesCobro.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.PagoId != null && a.Fecha > desde && a.Fecha <= hasta && a.Pago!.FechaPago <= desde)
            .GroupBy(a => a.Pago!.MetodoPago).Select(g => new { Medio = g.Key, Total = g.Sum(a => a.Pago!.Monto) }).ToListAsync();
        return (Enum.GetValues<MetodoPago>().Select(m => new TotalMedio(m, cobrado.FirstOrDefault(c => c.Medio == m)?.Total ?? 0m,
            devuelto.FirstOrDefault(d => d.Medio == m)?.Total ?? 0m)).ToList(), cobrado.Sum(c => c.N));
    }

    private static bool Importe(decimal v) => v >= 0m && v <= Maximo && decimal.Round(v, 2) == v;
}
