using System.Data;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services
{
    /// Datos del taller que encabezan los comprobantes. Registro único.
    public class ConfiguracionNegocioService
    {
        private readonly MecaniCarContext _context;
        private readonly PermisoService _permisos;
        private readonly AuditoriaService _auditoria;

        public ConfiguracionNegocioService(MecaniCarContext context, PermisoService permisos, AuditoriaService auditoria)
        {
            _context = context;
            _permisos = permisos;
            _auditoria = auditoria;
        }

        /// Lectura sin permiso: la usan los comprobantes para armar la cabecera.
        public async Task<ConfiguracionNegocio> ObtenerAsync()
        {
            // La clave es IDENTITY: el registro unico se ubica por orden, no asumiendo Id = 1.
            var actual = await _context.ConfiguracionNegocio.AsNoTracking()
                .OrderBy(c => c.Id).FirstOrDefaultAsync();

            return actual ?? new ConfiguracionNegocio { Nombre = "MecaniCar360" };
        }

        public async Task<ServiceResult<ConfiguracionNegocio>> ObtenerParaEdicionAsync(int usuarioSolicitanteId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioSolicitanteId, "NEGOCIO_CONFIGURAR"))
                return ServiceResult<ConfiguracionNegocio>.Error("Acceso denegado.");

            return ServiceResult<ConfiguracionNegocio>.Ok(await ObtenerAsync());
        }

        public async Task<ServiceResult> GuardarAsync(ConfiguracionNegocio datos, byte[]? logo,
            string? logoTipoContenido, int usuarioSolicitanteId)
        {
            if (!await _permisos.TienePermisoAsync(usuarioSolicitanteId, "NEGOCIO_CONFIGURAR"))
                return ServiceResult.Error("Acceso denegado.");
            if (string.IsNullOrWhiteSpace(datos?.Nombre))
                return ServiceResult.Error("Debe ingresar el nombre del negocio.");

            if (_context.Database.CurrentTransaction != null)
                return ServiceResult.Error("La configuración requiere transacción propia.");

            await using var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                var actual = await _context.ConfiguracionNegocio.OrderBy(c => c.Id).FirstOrDefaultAsync();
                if (actual == null)
                {
                    // Sin Id: lo genera la base. Fijarlo rompe el INSERT (IDENTITY_INSERT OFF).
                    actual = new ConfiguracionNegocio { Nombre = datos.Nombre.Trim() };
                    _context.ConfiguracionNegocio.Add(actual);
                }

                actual.Nombre = datos.Nombre.Trim();
                actual.Cuit = datos.Cuit?.Trim();
                actual.Direccion = datos.Direccion?.Trim();
                actual.Telefono = datos.Telefono?.Trim();
                actual.Email = datos.Email?.Trim();
                actual.FechaActualizacion = DateTime.UtcNow;

                if (logo is { Length: > 0 })
                {
                    actual.Logo = logo;
                    actual.LogoTipoContenido = logoTipoContenido;
                }

                await _context.SaveChangesAsync();
                _auditoria.RegistrarOperacion("NEGOCIO_CONFIGURADO", "ConfiguracionNegocio", actual.Id, usuarioSolicitanteId);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult.Ok("Datos del negocio actualizados.");
            }
            catch
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                throw;
            }
        }
    }
}
