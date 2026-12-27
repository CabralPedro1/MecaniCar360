using MecaniCar360.Models.ViewModels;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services
{
    public class VehiculoService
    {
        private readonly MecaniCarContext _context;
        private readonly AuditoriaService _auditoria;
        private readonly PermisoService _permisoService;

        public VehiculoService(
            MecaniCarContext context,
            PermisoService permisoService, AuditoriaService auditoria)
        {
            _context = context;
            _auditoria = auditoria;
            _permisoService = permisoService;
        }

        // =====================================
        // CONSULTAS
        // =====================================

        public async Task<ServiceResult<Pagina<Vehiculo>>> ObtenerPaginaAsync(
            int usuarioSolicitanteId, string? busqueda, int pagina)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioSolicitanteId,
                "VEHICULO_VER"))
            {
                return ServiceResult<Pagina<Vehiculo>>.Error(
                    "No posee permisos para consultar vehículos.");
            }

            var consulta = _context.Vehiculos.AsNoTracking();
            foreach (var palabra in Pagina<Vehiculo>.Palabras(busqueda))
                consulta = consulta.Where(v => v.Patente.Contains(palabra) ||
                    (v.MarcaManual ?? "").Contains(palabra) || (v.ModeloManual ?? "").Contains(palabra) ||
                    (v.Marca != null && v.Marca.Nombre.Contains(palabra)) || (v.Modelo != null && v.Modelo.Nombre.Contains(palabra)) ||
                    v.DominiosVehiculares.Any(d => d.FechaHasta == null &&
                        ((d.Persona.Nombre ?? "").Contains(palabra) || (d.Persona.Apellido ?? "").Contains(palabra))));
            return ServiceResult<Pagina<Vehiculo>>.Ok(await Pagina<Vehiculo>.CrearAsync(consulta
                .Include(v => v.Marca)
                .Include(v => v.Modelo)
                .Include(v => v.DominiosVehiculares)
                    .ThenInclude(d => d.Persona)
                .OrderBy(v => v.Patente).ThenBy(v => v.Id), pagina, busqueda));
        }

        public async Task<ServiceResult<Vehiculo>> ObtenerPorIdAsync(
            int id,
            int usuarioSolicitanteId)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioSolicitanteId,
                "VEHICULO_VER"))
            {
                return ServiceResult<Vehiculo>.Error(
                    "No posee permisos para consultar vehículos.");
            }

            var vehiculo = await ObtenerVehiculoCompletoAsync(id);

            if (vehiculo == null)
                return ServiceResult<Vehiculo>.Error("Vehículo no encontrado.");

            return ServiceResult<Vehiculo>.Ok(vehiculo);
        }

        public async Task<ServiceResult<Vehiculo>> ObtenerPorIdParaEditarAsync(
            int id,
            int usuarioSolicitanteId)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioSolicitanteId,
                "VEHICULO_MODIFICAR"))
            {
                return ServiceResult<Vehiculo>.Error(
                    "No posee permisos para modificar vehículos.");
            }

            var vehiculo = await ObtenerVehiculoCompletoAsync(id);

            if (vehiculo == null)
                return ServiceResult<Vehiculo>.Error(
                    "Vehículo no encontrado.");

            return ServiceResult<Vehiculo>.Ok(vehiculo);
        }

        public async Task<ServiceResult<Vehiculo>> ObtenerPorPatenteAsync(
            string patente,
            int usuarioSolicitanteId)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioSolicitanteId,
                "VEHICULO_VER"))
            {
                return ServiceResult<Vehiculo>.Error(
                    "No posee permisos para consultar vehículos.");
            }

            patente = MecaniCar360.Helpers.PatenteVehiculo.Normalizar(patente);

            var vehiculo = await ConPatenteCanonica(_context.Vehiculos, patente)
                .Include(v => v.Marca)
                .Include(v => v.Modelo)
                .Include(v => v.DominiosVehiculares)
                    .ThenInclude(d => d.Persona)
                .FirstOrDefaultAsync();

            if (vehiculo == null)
                return ServiceResult<Vehiculo>.Error("Vehículo no encontrado.");

            return ServiceResult<Vehiculo>.Ok(vehiculo);
        }

        public async Task<ServiceResult<List<Modelo>>> ObtenerModelosPorMarcaAsync(int marcaId, int usuarioSolicitanteId)
        {
            if (!await _permisoService.TieneAlgunoAsync(usuarioSolicitanteId, "VEHICULO_VER", "VEHICULO_CREAR", "VEHICULO_MODIFICAR")) return ServiceResult<List<Modelo>>.Error("Acceso denegado.");

            var modelos = await _context.Modelos
                .Where(m => m.MarcaId == marcaId && m.Activo)
                .OrderBy(m => m.Nombre)
                .ToListAsync();

            return ServiceResult<List<Modelo>>.Ok(modelos);
        }

        public async Task<ServiceResult<List<Vehiculo>>>
            ObtenerVehiculosPropiosAsync(int usuarioId)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioId,
                "CLIENTE_VEHICULO_VER"))
            {
                return ServiceResult<List<Vehiculo>>.Error(
                    "No posee permisos para consultar sus vehículos.");
            }

            var personaId = await _permisoService.ObtenerPersonaActivaIdAsync(usuarioId);

            if (!personaId.HasValue)
            {
                return ServiceResult<List<Vehiculo>>.Error(
                    "Usuario no encontrado o inactivo.");
            }

            var vehiculos = await _context.Vehiculos
                .Include(v => v.Marca)
                .Include(v => v.Modelo)
                .Where(v =>
                    v.Activo &&
                    v.DominiosVehiculares.Any(d =>
                        d.PersonaId == personaId.Value &&
                        d.FechaHasta == null))
                .OrderBy(v => v.Patente)
                .ToListAsync();

            return ServiceResult<List<Vehiculo>>.Ok(vehiculos);
        }

        public async Task<ServiceResult<Vehiculo>>
            ObtenerVehiculoPropioAsync(
                int usuarioId,
                int vehiculoId)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioId,
                "CLIENTE_VEHICULO_VER"))
            {
                return ServiceResult<Vehiculo>.Error(
                    "No posee permisos para consultar sus vehículos.");
            }

            var personaId = await _permisoService.ObtenerPersonaActivaIdAsync(usuarioId);

            if (!personaId.HasValue)
            {
                return ServiceResult<Vehiculo>.Error(
                    "Usuario no encontrado o inactivo.");
            }

            var vehiculo = await _context.Vehiculos
                .Include(v => v.Marca)
                .Include(v => v.Modelo)
                .FirstOrDefaultAsync(v =>
                    v.Id == vehiculoId &&
                    v.Activo &&
                    v.DominiosVehiculares.Any(d =>
                        d.PersonaId == personaId.Value &&
                        d.FechaHasta == null));

            if (vehiculo == null)
                return ServiceResult<Vehiculo>.Error(
                    "Vehículo no encontrado.");

            return ServiceResult<Vehiculo>.Ok(vehiculo);
        }

        // =====================================
        // ABM
        // =====================================

        public async Task<ServiceResult> CrearAsync(
            Vehiculo vehiculo,
            int usuarioSolicitanteId)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioSolicitanteId,
                "VEHICULO_CREAR"))
            {
                return ServiceResult.Error(
                    "No posee permisos para crear vehículos.");
            }

            return await CrearValidadoAsync(vehiculo, usuarioSolicitanteId);
        }

        // Sólo para los casos de uso que ya resolvieron actor, permiso y titular en servidor.
        internal async Task<ServiceResult> CrearValidadoAsync(Vehiculo vehiculo, int? actor = null)
        {
            var errorPatente = MecaniCar360.Helpers.PatenteVehiculo.Validar(vehiculo.Patente, null, out var patente);
            if (errorPatente != null)
                return ServiceResult.Error(errorPatente);
            vehiculo.Patente = patente;

            var validacion = await ValidarVehiculoAsync(vehiculo);

            if (!validacion.Exitoso)
                return validacion;

            vehiculo.Patente = vehiculo.Patente.Trim().ToUpper();

            if (!string.IsNullOrWhiteSpace(vehiculo.Vin))
                vehiculo.Vin = vehiculo.Vin.Trim().ToUpper();

            vehiculo.FechaCreacion = DateTime.Now;
            vehiculo.Activo = true;

            vehiculo.Id = 0; vehiculo.Marca = null!; vehiculo.Modelo = null!;
            vehiculo.DominiosVehiculares = new(); vehiculo.Turnos = new(); vehiculo.IngresosVehiculo = new();
            _context.Vehiculos.Add(vehiculo);

            if (actor.HasValue) await _auditoria.GuardarCambioAsync(vehiculo, "VEHICULO_CREADO", actor.Value, true);
            else await GuardarCambiosAsync();

            return ServiceResult.Ok("Vehículo creado correctamente.");
        }

        public async Task<ServiceResult> EditarAsync(
            Vehiculo vehiculo,
            int usuarioSolicitanteId)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioSolicitanteId,
                "VEHICULO_MODIFICAR"))
            {
                return ServiceResult.Error(
                    "No posee permisos para modificar vehículos.");
            }

            var existente = await _context.Vehiculos.FindAsync(vehiculo.Id);

            if (existente == null)
                return ServiceResult.Error("Vehículo no encontrado.");

            if (!existente.Activo)
                return ServiceResult.Error("No se puede editar un vehículo desactivado.");

            var errorPatente = MecaniCar360.Helpers.PatenteVehiculo.Validar(vehiculo.Patente, existente.Patente, out var patente);
            if (errorPatente != null)
                return ServiceResult.Error(errorPatente);
            vehiculo.Patente = patente;

            var validacion = await ValidarVehiculoAsync(vehiculo, vehiculo.Id);

            if (!validacion.Exitoso)
                return validacion;

            existente.Patente = vehiculo.Patente.Trim().ToUpper();

            existente.Vin = string.IsNullOrWhiteSpace(vehiculo.Vin)
                ? null
                : vehiculo.Vin.Trim().ToUpper();

            existente.MarcaId = vehiculo.MarcaId;
            existente.ModeloId = vehiculo.ModeloId;
            existente.MarcaManual = vehiculo.MarcaManual;
            existente.ModeloManual = vehiculo.ModeloManual;
            existente.Anio = vehiculo.Anio;
            existente.Color = vehiculo.Color;
            existente.Motor = vehiculo.Motor;
            existente.Version = vehiculo.Version;
            existente.Kilometraje = vehiculo.Kilometraje;

            await _auditoria.GuardarCambioAsync(existente, "VEHICULO_MODIFICADO", usuarioSolicitanteId, false);

            return ServiceResult.Ok("Vehículo actualizado correctamente.");
        }

        public async Task<ServiceResult> CambiarEstadoAsync(
            int id,
            int usuarioSolicitanteId)
        {
            if (!await _permisoService.TienePermisoAsync(
                usuarioSolicitanteId,
                "VEHICULO_MODIFICAR"))
            {
                return ServiceResult.Error(
                    "No posee permisos para modificar vehículos.");
            }

            var vehiculo = await _context.Vehiculos.FindAsync(id);

            if (vehiculo == null)
                return ServiceResult.Error("Vehículo no encontrado.");

            vehiculo.Activo = !vehiculo.Activo;

            await _auditoria.GuardarCambioAsync(vehiculo, vehiculo.Activo ? "VEHICULO_ACTIVADO" : "VEHICULO_DESACTIVADO", usuarioSolicitanteId, false);

            return ServiceResult.Ok(
                vehiculo.Activo
                    ? "Vehículo activado correctamente."
                    : "Vehículo desactivado correctamente.");
        }


        // =====================================
        // MÉTODOS PRIVADOS
        // =====================================

        private async Task<Vehiculo?> ObtenerVehiculoCompletoAsync(int id)
        {
            return await _context.Vehiculos
                .Include(v => v.Marca)
                .Include(v => v.Modelo)
                .Include(v => v.DominiosVehiculares)
                    .ThenInclude(d => d.Persona)
                .FirstOrDefaultAsync(v => v.Id == id);
        }


        private async Task<bool> ExistePatenteAsync(
            string patente,
            int? excluirId = null)
        {
            patente = MecaniCar360.Helpers.PatenteVehiculo.Normalizar(patente);

            return await ConPatenteCanonica(_context.Vehiculos, patente).AnyAsync(v =>
                !excluirId.HasValue || v.Id != excluirId.Value);
        }

        // Compara en SQL la forma canónica de las patentes guardadas: los registros anteriores a la
        // normalización pueden contener separadores ("AB-123-CD" equivale a "AB123CD"). Usa exactamente
        // los mismos separadores que PatenteVehiculo.Separadores; una prueba verifica que coincidan.
        public static IQueryable<Vehiculo> ConPatenteCanonica(IQueryable<Vehiculo> vehiculos, string canonica) =>
            vehiculos.Where(v => v.Patente.Replace(" ", "").Replace("\t", "").Replace(" ", "")
                .Replace("-", "").Replace(".", "").ToUpper() == canonica);

        private async Task<bool> ExisteVinAsync(
            string? vin,
            int? excluirId = null)
        {
            if (string.IsNullOrWhiteSpace(vin))
                return false;

            vin = vin.Trim().ToUpper();

            return await _context.Vehiculos.AnyAsync(v =>
                v.Vin == vin &&
                (!excluirId.HasValue || v.Id != excluirId.Value));
        }

        private async Task<ServiceResult> ValidarVehiculoAsync(
            Vehiculo vehiculo,
            int? excluirId = null)
        {
            if (string.IsNullOrWhiteSpace(vehiculo.Patente))
                return ServiceResult.Error("Debe ingresar la patente.");

            if (await ExistePatenteAsync(vehiculo.Patente, excluirId))
                return ServiceResult.Error("Ya existe un vehículo con esa patente.");

            if (await ExisteVinAsync(vehiculo.Vin, excluirId))
                return ServiceResult.Error("Ya existe un vehículo con ese VIN.");

            if (!MecaniCar360.Helpers.ReferenciaVehiculo.EsValida(vehiculo.MarcaId, vehiculo.ModeloId, vehiculo.MarcaManual, vehiculo.ModeloManual))
                return ServiceResult.Error("La combinación de marca y modelo no es válida.");
            if (vehiculo.MarcaId.HasValue && !await _context.Marcas.AnyAsync(m => m.Id == vehiculo.MarcaId && m.Activo))
                return ServiceResult.Error("La marca seleccionada no existe o está inactiva.");
            if (vehiculo.ModeloId.HasValue && !await _context.Modelos.AnyAsync(m => m.Id == vehiculo.ModeloId && m.Activo && m.MarcaId == vehiculo.MarcaId))
                return ServiceResult.Error("El modelo no pertenece a la marca seleccionada o está inactivo.");
            vehiculo.MarcaManual = string.IsNullOrWhiteSpace(vehiculo.MarcaManual) ? null : vehiculo.MarcaManual.Trim();
            vehiculo.ModeloManual = string.IsNullOrWhiteSpace(vehiculo.ModeloManual) ? null : vehiculo.ModeloManual.Trim();

            return ServiceResult.Ok();
        }

        private async Task GuardarCambiosAsync()
        {
            await _context.SaveChangesAsync();
        }

    }
}
