using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services;
public partial class StockService
{
    public async Task<ServiceResult<CompatibilidadesRepuestoViewModel>> ObtenerCompatibilidadesAsync(int repuestoId, int usuarioId)
    {
        if (!await _permisos.EsAdministradorAsync(usuarioId) || !await UsuarioAutorizadoAsync(usuarioId, "STOCK_MODIFICAR"))
            return ServiceResult<CompatibilidadesRepuestoViewModel>.Error("Acceso denegado.");
        var repuesto = await _context.Repuestos.AsNoTracking().FirstOrDefaultAsync(r => r.Id == repuestoId);
        if (repuesto == null) return ServiceResult<CompatibilidadesRepuestoViewModel>.Error("Repuesto no encontrado.");
        var relaciones = await _context.RepuestoModelosCompatibles.AsNoTracking().Where(c => c.RepuestoId == repuestoId)
            .OrderBy(c => c.Modelo.Marca.Nombre).ThenBy(c => c.Modelo.Nombre)
            .Select(c => new CompatibilidadModelo(c.ModeloId, c.Modelo.Marca.Nombre + " — " + c.Modelo.Nombre)).ToListAsync();
        var modelos = await _context.Modelos.AsNoTracking().Where(m => m.Activo && m.Marca.Activo)
            .OrderBy(m => m.Marca.Nombre).ThenBy(m => m.Nombre)
            .Select(m => new SelectListItem { Value = m.Id.ToString(), Text = m.Marca.Nombre + " — " + m.Nombre }).ToListAsync();
        return ServiceResult<CompatibilidadesRepuestoViewModel>.Ok(new(repuestoId, repuesto.Nombre, relaciones, modelos));
    }

    public async Task<ServiceResult> CambiarCompatibilidadAsync(int repuestoId, int modeloId, bool agregar, int usuarioId)
    {
        if (!await _permisos.EsAdministradorAsync(usuarioId) || !await UsuarioAutorizadoAsync(usuarioId, "STOCK_MODIFICAR"))
            return ServiceResult.Error("Acceso denegado.");
        if (repuestoId <= 0 || modeloId <= 0) return ServiceResult.Error("Seleccione repuesto y modelo válidos.");
        return await EjecutarStockAsync(async () =>
        {
            // El interceptor adquiere primero el bloqueo global de integridad.
            var repuesto = await _context.Repuestos.FromSqlInterpolated(
                $"SELECT * FROM [Repuestos] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {repuestoId}").FirstOrDefaultAsync();
            if (repuesto == null) return ServiceResult.Error("Repuesto no encontrado.");
            await _context.Entry(repuesto).ReloadAsync();
            if (!await _permisos.EsAdministradorAsync(usuarioId) || !await UsuarioAutorizadoAsync(usuarioId, "STOCK_MODIFICAR"))
                return ServiceResult.Error("Acceso denegado.");
            if (agregar && (!repuesto.Activo || !await _context.Modelos.AnyAsync(m => m.Id == modeloId && m.Activo && m.Marca.Activo)))
                return ServiceResult.Error("Seleccione un repuesto, marca y modelo activos.");
            var actual = await _context.RepuestoModelosCompatibles.SingleOrDefaultAsync(c => c.RepuestoId == repuestoId && c.ModeloId == modeloId);
            if (agregar == (actual != null)) return ServiceResult.Ok("La compatibilidad ya se encuentra en el estado solicitado.");
            RegistrarCambioCompatibilidad(actual ?? new RepuestoModeloCompatible { RepuestoId = repuestoId, ModeloId = modeloId }, agregar, usuarioId);
            return ServiceResult.Ok(agregar ? "Compatibilidad registrada." : "Compatibilidad retirada.");
        });
    }

    private void RegistrarCambioCompatibilidad(RepuestoModeloCompatible relacion, bool agregar, int usuarioId)
    {
        // RegistrarOperacion exige que el actor autenticado coincida; el wrapper confirma ambos cambios juntos.
        _auditoria.RegistrarOperacion(agregar ? "COMPATIBILIDAD_REPUESTO_AGREGADA" : "COMPATIBILIDAD_REPUESTO_RETIRADA",
            "RepuestoModeloCompatible", relacion.RepuestoId, usuarioId, $"Modelo #{relacion.ModeloId}.");
        if (agregar) _context.RepuestoModelosCompatibles.Add(relacion);
        else _context.RepuestoModelosCompatibles.Remove(relacion);
    }

    internal static IQueryable<Repuesto> Compatibles(IQueryable<Repuesto> repuestos, IQueryable<RepuestoModeloCompatible> relaciones, int? modeloId) =>
        repuestos.Where(r => r.Activo && modeloId.HasValue && relaciones.Any(c => c.RepuestoId == r.Id && c.ModeloId == modeloId));

    public async Task<ServiceResult<List<RepuestoTecnicoDto>>> ObtenerRepuestosCompatiblesAsync(int usuarioId, int? modeloId)
    {
        if (!await UsuarioAutorizadoAsync(usuarioId, "STOCK_VER")) return ServiceResult<List<RepuestoTecnicoDto>>.Error("Acceso denegado.");
        var datos = await Compatibles(_context.Repuestos.AsNoTracking(), _context.RepuestoModelosCompatibles, modeloId)
            .OrderBy(r => r.Nombre).Select(r => new RepuestoTecnicoDto(r.Id, r.SKU, r.Nombre, r.Compatibilidad, r.StockActual, r.StockMinimo)).ToListAsync();
        return ServiceResult<List<RepuestoTecnicoDto>>.Ok(datos);
    }
}
