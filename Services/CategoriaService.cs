using System.Data;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services
{
    /// R06: alta, baja y modificación de categorías de repuestos.
    public class CategoriaService
    {
        private readonly MecaniCarContext _context;
        private readonly PermisoService _permisos;
        private readonly AuditoriaService _auditoria;

        public CategoriaService(MecaniCarContext context, PermisoService permisos, AuditoriaService auditoria)
        {
            _context = context;
            _permisos = permisos;
            _auditoria = auditoria;
        }

        //====================================
        // CONSULTAS
        //====================================

        public async Task<ServiceResult<List<Categoria>>> ObtenerTodasAsync(int usuarioSolicitanteId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioSolicitanteId, "CATEGORIA_VER"))
                return ServiceResult<List<Categoria>>.Error("Acceso denegado.");

            var categorias = await _context.Categorias
                .Include(c => c.Repuestos)
                .OrderBy(c => c.Nombre)
                .ToListAsync();

            return ServiceResult<List<Categoria>>.Ok(categorias);
        }

        public async Task<ServiceResult<Categoria>> ObtenerPorIdAsync(int id, int usuarioSolicitanteId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioSolicitanteId, "CATEGORIA_VER"))
                return ServiceResult<Categoria>.Error("Acceso denegado.");

            var categoria = await _context.Categorias
                .Include(c => c.Repuestos)
                .FirstOrDefaultAsync(c => c.Id == id);

            return categoria == null
                ? ServiceResult<Categoria>.Error("Categoría no encontrada.")
                : ServiceResult<Categoria>.Ok(categoria);
        }

        /// Opciones activas para los desplegables de repuestos.
        public Task<List<Categoria>> ActivasAsync() =>
            _context.Categorias.Where(c => c.Activo).OrderBy(c => c.Nombre).ToListAsync();

        //====================================
        // MÉTODOS PRIVADOS
        //====================================

        private async Task<ServiceResult> EjecutarAsync(Func<Task<ServiceResult>> accion)
        {
            if (_context.Database.CurrentTransaction != null)
                return ServiceResult.Error("La operación de categoría requiere transacción propia.");
            await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                var resultado = await accion();
                if (!resultado.Exitoso)
                {
                    await tx.RollbackAsync();
                    _context.ChangeTracker.Clear();
                    return resultado;
                }
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return resultado;
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                if (Conflicto(ex)) return ServiceResult.Error("Conflicto de datos o concurrencia. Actualice antes de reintentar.");
                throw;
            }
        }

        private static bool Conflicto(Exception ex) =>
            ex is SqlException sql && sql.Number is 1205 or 1222 or 2601 or 2627 or 547 or 8152 or 2628 ||
            ex.InnerException != null && Conflicto(ex.InnerException);

        private async Task<bool> ExisteNombreAsync(string nombre, int? excluirId = null)
        {
            var clave = nombre.Trim().ToUpper();
            return await _context.Categorias.AnyAsync(c =>
                c.Nombre.ToUpper() == clave && (!excluirId.HasValue || c.Id != excluirId.Value));
        }

        //====================================
        // ABM
        //====================================

        public async Task<ServiceResult> CrearAsync(Categoria categoria, int usuarioSolicitanteId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioSolicitanteId, "CATEGORIA_CREAR"))
                return ServiceResult.Error("Acceso denegado.");
            if (string.IsNullOrWhiteSpace(categoria?.Nombre))
                return ServiceResult.Error("Debe ingresar el nombre de la categoría.");

            return await EjecutarAsync(async () =>
            {
                if (await ExisteNombreAsync(categoria.Nombre))
                    return ServiceResult.Error("Ya existe una categoría con ese nombre.");

                var nueva = new Categoria
                {
                    Nombre = categoria.Nombre.Trim(),
                    Descripcion = categoria.Descripcion?.Trim(),
                    Activo = true,
                    FechaCreacion = DateTime.UtcNow
                };
                _context.Categorias.Add(nueva);
                await _context.SaveChangesAsync();
                _auditoria.RegistrarOperacion("CATEGORIA_CREADA", "Categoria", nueva.Id, usuarioSolicitanteId);
                return ServiceResult.Ok("Categoría creada correctamente.");
            });
        }

        public async Task<ServiceResult> EditarAsync(Categoria categoria, int usuarioSolicitanteId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioSolicitanteId, "CATEGORIA_MODIFICAR"))
                return ServiceResult.Error("Acceso denegado.");
            if (string.IsNullOrWhiteSpace(categoria?.Nombre))
                return ServiceResult.Error("Debe ingresar el nombre de la categoría.");

            return await EjecutarAsync(async () =>
            {
                var existente = await _context.Categorias.FirstOrDefaultAsync(c => c.Id == categoria.Id);
                if (existente == null) return ServiceResult.Error("Categoría no encontrada.");
                if (await ExisteNombreAsync(categoria.Nombre, categoria.Id))
                    return ServiceResult.Error("Ya existe otra categoría con ese nombre.");

                existente.Nombre = categoria.Nombre.Trim();
                existente.Descripcion = categoria.Descripcion?.Trim();
                _auditoria.RegistrarOperacion("CATEGORIA_MODIFICADA", "Categoria", existente.Id, usuarioSolicitanteId);
                return ServiceResult.Ok("Categoría actualizada correctamente.");
            });
        }

        public async Task<ServiceResult> CambiarEstadoAsync(int id, int usuarioSolicitanteId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioSolicitanteId, "CATEGORIA_DESACTIVAR"))
                return ServiceResult.Error("Acceso denegado.");

            return await EjecutarAsync(async () =>
            {
                var categoria = await _context.Categorias.FirstOrDefaultAsync(c => c.Id == id);
                if (categoria == null) return ServiceResult.Error("Categoría no encontrada.");

                if (categoria.Activo && await _context.Repuestos.AnyAsync(r => r.CategoriaId == id && r.Activo))
                    return ServiceResult.Error("No se puede desactivar: tiene repuestos activos asignados.");

                categoria.Activo = !categoria.Activo;
                _auditoria.RegistrarOperacion(categoria.Activo ? "CATEGORIA_ACTIVADA" : "CATEGORIA_DESACTIVADA",
                    "Categoria", categoria.Id, usuarioSolicitanteId);
                return ServiceResult.Ok(categoria.Activo ? "Categoría activada." : "Categoría desactivada.");
            });
        }
    }
}
