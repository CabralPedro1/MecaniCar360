using MecaniCar360.Models.ViewModels;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services
{
    public partial class StockService
    {
        private readonly MecaniCarContext _context;
        private readonly NotificacionService _notificaciones;
        private readonly AuditoriaService _auditoria;
        private readonly PermisoService _permisos;

        public StockService(MecaniCarContext context, PermisoService permisos, AuditoriaService auditoria, NotificacionService notificaciones)
        {
            _context = context;
            _notificaciones = notificaciones;
            _auditoria = auditoria;
            _permisos = permisos;
        }

        // =====================================
        // CONSULTAS
        // =====================================

        public async Task<ServiceResult<List<Repuesto>>> ObtenerRepuestosAsync(int usuarioSolicitanteId)
        {
            if (!await UsuarioAutorizadoAsync(usuarioSolicitanteId, "STOCK_VER") || !await UsuarioAutorizadoAsync(usuarioSolicitanteId, "PROVEEDOR_VER")) return ServiceResult<List<Repuesto>>.Error("Acceso denegado.");

            var repuestos = await _context.Repuestos
                .Include(r => r.Proveedores)
                    .ThenInclude(pr => pr.Proveedor)
                .OrderBy(r => r.Nombre)
                .ToListAsync();

            return ServiceResult<List<Repuesto>>.Ok(repuestos);
        }

        public async Task<ServiceResult<Repuesto>> ObtenerRepuestoAsync(int id, int usuarioSolicitanteId)
        {
            if (!await UsuarioAutorizadoAsync(usuarioSolicitanteId, "STOCK_VER") || !await UsuarioAutorizadoAsync(usuarioSolicitanteId, "PROVEEDOR_VER")) return ServiceResult<Repuesto>.Error("Acceso denegado.");

            var repuesto = await ObtenerRepuestoCompletoAsync(id);

            if (repuesto == null)
                return ServiceResult<Repuesto>.Error("Repuesto no encontrado.");

            return ServiceResult<Repuesto>.Ok(repuesto);
        }

        public async Task<ServiceResult<Pagina<MovimientoStock>>> ObtenerMovimientosAsync(int usuarioSolicitanteId, string? busqueda = null, int pagina = 1)
        {
            if (!await UsuarioAutorizadoAsync(usuarioSolicitanteId, "STOCK_MOVIMIENTO_VER") || !await UsuarioAutorizadoAsync(usuarioSolicitanteId, "PROVEEDOR_VER")) return ServiceResult<Pagina<MovimientoStock>>.Error("Acceso denegado.");

            var consulta = _context.MovimientosStock.AsNoTracking();
            foreach (var palabra in Pagina<MovimientoStock>.Palabras(busqueda))
            {
                var orden = int.TryParse(palabra.TrimStart('#'), out var n) ? n : 0;
                consulta = consulta.Where(m => m.OrdenTrabajoId == orden || m.Repuesto.Nombre.Contains(palabra) || m.Repuesto.SKU.Contains(palabra) ||
                    (m.ProveedorRepuesto != null && m.ProveedorRepuesto.Proveedor.Nombre.Contains(palabra)) || (m.Observaciones ?? "").Contains(palabra));
            }
            var movimientos = await Pagina<MovimientoStock>.CrearAsync(consulta
                .Include(m => m.Repuesto)
                .Include(m => m.ProveedorRepuesto)
                    // Navegacion opcional traducida por EF; no se evalua sobre objetos en memoria.
                    .ThenInclude(pr => pr!.Proveedor)
                .Include(m => m.RealizadoPorUsuario)
                    .ThenInclude(u => u.Persona)
                .OrderByDescending(m => m.Fecha).ThenByDescending(m => m.Id), pagina, busqueda);

            return ServiceResult<Pagina<MovimientoStock>>.Ok(movimientos);
        }

        public async Task<ServiceResult<List<ProveedorRepuesto>>> ObtenerProveedoresDeRepuestoAsync(int repuestoId, int usuarioSolicitanteId)
        {
            if (!await UsuarioAutorizadoAsync(usuarioSolicitanteId, "STOCK_PROVEEDOR_MODIFICAR") || !await UsuarioAutorizadoAsync(usuarioSolicitanteId, "PROVEEDOR_VER")) return ServiceResult<List<ProveedorRepuesto>>.Error("Acceso denegado.");

            var proveedores = await _context.ProveedorRepuestos
                .Include(pr => pr.Proveedor)
                .Where(pr => pr.RepuestoId == repuestoId)
                .OrderByDescending(pr => pr.Principal)
                .ThenBy(pr => pr.Proveedor.Nombre)
                .ToListAsync();

            return ServiceResult<List<ProveedorRepuesto>>.Ok(proveedores);
        }

        public async Task<ServiceResult<ProveedorRepuesto>> ObtenerRelacionProveedorAsync(int proveedorRepuestoId, int usuarioSolicitanteId)
        {
            if (!await UsuarioAutorizadoAsync(usuarioSolicitanteId, "STOCK_PROVEEDOR_MODIFICAR") || !await UsuarioAutorizadoAsync(usuarioSolicitanteId, "PROVEEDOR_VER")) return ServiceResult<ProveedorRepuesto>.Error("Acceso denegado.");

            var relacion = await ObtenerRelacionProveedorCompletaAsync(proveedorRepuestoId);

            if (relacion == null)
                return ServiceResult<ProveedorRepuesto>.Error("Relación no encontrada.");

            return ServiceResult<ProveedorRepuesto>.Ok(relacion);
        }


        // =====================================
        // ASOCIACIONES CON PROVEEDORES
        // =====================================

        public async Task<(
            bool Existe,
            int StockActual,
            int StockMinimo,
            int CantidadNecesaria,
            int CantidadFaltante,
            bool QuedaBajoMinimo)>
            AnalizarDisponibilidadAsync(
                int repuestoId,
                int cantidadNecesaria, int usuarioSolicitanteId)
        {
            if (repuestoId <= 0 || cantidadNecesaria <= 0 || !await UsuarioAutorizadoAsync(usuarioSolicitanteId, "STOCK_VER")) return (false, 0, 0, cantidadNecesaria, cantidadNecesaria, false);

            var repuesto =
                await _context.Repuestos
                    .FirstOrDefaultAsync(r =>
                        r.Id == repuestoId &&
                        r.Activo);

            if (repuesto == null)
            {
                return (
                    false,
                    0,
                    0,
                    cantidadNecesaria,
                    cantidadNecesaria,
                    false);
            }

            var cantidadFaltante =
                Math.Max(
                    0,
                    cantidadNecesaria -
                    repuesto.StockActual);

            var stockDespues =
                Math.Max(
                    0,
                    repuesto.StockActual -
                    cantidadNecesaria);

            var quedaBajoMinimo =
                stockDespues <=
                repuesto.StockMinimo;

            return (
                true,
                repuesto.StockActual,
                repuesto.StockMinimo,
                cantidadNecesaria,
                cantidadFaltante,
                quedaBajoMinimo);
        }


        // =====================================
        // NOTIFICACIONES DE STOCK
        // =====================================

        private async Task<Repuesto?> ObtenerRepuestoActivoAsync(int id)
        {
            return await _context.Repuestos
                .FirstOrDefaultAsync(r => r.Id == id && r.Activo);
        }

        private async Task<Repuesto?> ObtenerRepuestoCompletoAsync(int id)
        {
            return await _context.Repuestos
                .Include(r => r.Proveedores)
                    .ThenInclude(pr => pr.Proveedor)
                .Include(r => r.Movimientos)
                    .ThenInclude(m => m.RealizadoPorUsuario)
                        .ThenInclude(u => u.Persona)
                .FirstOrDefaultAsync(r => r.Id == id && r.Activo);
        }

        private async Task<ProveedorRepuesto?> ObtenerRelacionProveedorCompletaAsync(int id)
        {
            return await _context.ProveedorRepuestos
                .Include(pr => pr.Proveedor)
                .Include(pr => pr.Repuesto)
                .FirstOrDefaultAsync(pr => pr.Id == id);
        }


        private async Task<bool> ExisteSkuAsync(string sku, int? excluirId = null)
        {
            sku = sku.Trim().ToUpper();

            return await _context.Repuestos.AnyAsync(r =>
                r.SKU == sku &&
                (!excluirId.HasValue || r.Id != excluirId.Value));
        }

        private async Task<ServiceResult> ValidarRepuestoAsync(
            Repuesto repuesto,
            int? excluirId = null)
        {
            if (string.IsNullOrWhiteSpace(repuesto.SKU))
                return ServiceResult.Error("Debe ingresar un SKU.");

            if (string.IsNullOrWhiteSpace(repuesto.Nombre))
                return ServiceResult.Error("Debe ingresar un nombre.");

            if (!PrecioValido(repuesto.PrecioVenta))
                return ServiceResult.Error("El precio de venta debe ser mayor a cero.");

            if (repuesto.StockActual < 0)
                return ServiceResult.Error("El stock no puede ser negativo.");

            if (repuesto.StockMinimo < 0)
                return ServiceResult.Error("El stock mínimo no puede ser negativo.");

            if (repuesto.SKU.Length > 30 || repuesto.Nombre.Length > 150 || repuesto.Marca?.Length > 100 ||
                repuesto.Modelo?.Length > 100 || repuesto.Compatibilidad?.Length > 300)
                return ServiceResult.Error("Los datos del repuesto exceden las longitudes permitidas.");

            if (await ExisteSkuAsync(repuesto.SKU, excluirId))
                return ServiceResult.Error("Ya existe un repuesto con ese SKU.");

            return ServiceResult.Ok();
        }

        


    }
}
