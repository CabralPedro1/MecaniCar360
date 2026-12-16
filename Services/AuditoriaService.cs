using System.Security.Claims;
using MecaniCar360.Data;
using MecaniCar360.Models;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services
{
    public sealed partial class AuditoriaService
    {
        private readonly MecaniCarContext _context;
        private readonly IHttpContextAccessor _accessor;
        private readonly IServiceScopeFactory _scopes;
        private readonly ILogger<AuditoriaService> _logger;
        private readonly PermisoService _permisos;

        public AuditoriaService(MecaniCarContext context, IHttpContextAccessor accessor,
            IServiceScopeFactory scopes, ILogger<AuditoriaService> logger, PermisoService permisos)
        {
            _context = context;
            _accessor = accessor;
            _scopes = scopes;
            _logger = logger;
            _permisos = permisos;
        }

        // Sólo prepara el INSERT. El Service de negocio controla SaveChanges y la transacción.
        // El ID esperado se compara con Claims; nunca establece la identidad del auditor.
        internal Auditoria RegistrarOperacion(string accion, string entidad, int? entidadId,
            int usuarioEsperado, string? descripcion = null)
        {
            var actor = ObtenerActor();
            if (!actor.HasValue || actor != usuarioEsperado)
                throw new UnauthorizedAccessException("La identidad de auditoría no coincide con el solicitante.");

            var registro = Crear(accion, entidad, entidadId, actor, descripcion);
            registro.SesionAuditoriaId = SesionAuditoria.LeerId(_accessor.HttpContext?.User);
            _context.Auditorias.Add(registro);
            return registro;
        }

        // Evento limitado: el destinatario no es el actor autenticado.
        internal void RegistrarActivacionCliente(int usuarioId)
        {
            _context.Auditorias.Add(Crear("CLIENTE_ACTIVADO", "Usuario", usuarioId, null,
                "Cuenta activada mediante invitacion."));
        }


        // Bootstrap local o prueba de titularidad por token: no atribuir una sesión web inexistente.
        internal static void RegistrarBootstrapAdmin(MecaniCarContext db, string accion, int usuarioId)
        {
            if (accion is not ("ADMIN_ACTIVACION_PENDIENTE" or "ADMIN_ENLACE_EMITIDO" or
                "ADMIN_ENVIO_FALLIDO" or "ADMIN_ACTIVADO")) throw new ArgumentException("Evento no permitido.");
            db.Auditorias.Add(Crear(accion, "Usuario", usuarioId, null, "Activación inicial administrativa."));
        }
        // Eventos del bloqueo temporal por intentos fallidos (SEG-04): sin actor autenticado, sólo el Id del usuario.
        internal static void RegistrarEventoCuenta(MecaniCarContext db, string accion, int usuarioId, string descripcion)
        {
            if (accion is not ("CUENTA_BLOQUEADA" or "CUENTA_DESBLOQUEADA")) throw new ArgumentException("Evento no permitido.");
            db.Auditorias.Add(Crear(accion, "Usuario", usuarioId, null, descripcion));
        }

        // Cambio de correo de acceso de CLIENTE: solicitud y rechazo los realiza el cliente autenticado; la confirmación se prueba
        // con el enlace del nuevo correo (sin actor). La descripción nunca incluye direcciones de correo.
        internal static void RegistrarEmailCliente(MecaniCarContext db, string accion, int usuarioId, int? actor, string descripcion)
        {
            if (accion is not ("CLIENTE_EMAIL_SOLICITADO" or "CLIENTE_EMAIL_CONFIRMADO" or "CLIENTE_EMAIL_RECHAZADO"))
                throw new ArgumentException("Evento no permitido.");
            db.Auditorias.Add(Crear(accion, "Usuario", usuarioId, actor, descripcion));
        }

        public Task RegistrarLoginFallidoAsync() => RegistrarSesionAsync("LOGIN_FALLIDO", null);
        public Task RegistrarLogoutAsync() => CerrarSesionAuditadaAsync();

        private int? ObtenerActor()
        {
            var principal = _accessor.HttpContext?.User;
            return principal?.Identity?.IsAuthenticated == true &&
                int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id > 0
                    ? id : null;
        }

        internal void RegistrarPasswordCliente(int usuarioId, bool agregada)
        {
            // La prueba de titularidad es el enlace; no atribuir el evento a una cookie ajena.
            _context.Auditorias.Add(Crear(agregada ? "PASSWORD_CLIENTE_AGREGADA" : "PASSWORD_CLIENTE_RESTABLECIDA",
                "Usuario", usuarioId, null, "Credencial establecida mediante enlace de correo verificado."));
        }

        internal void RegistrarOnboarding(string accion, string entidad, int entidadId, int? actor = null)
        {
            if (accion is not ("AUTORREGISTRO_SOLICITADO" or "CLIENTE_CREADO" or "INVITACION_PUBLICA_EMITIDA" or "INVITACION_PUBLICA_ENVIO_FALLIDO"))
                throw new ArgumentException("Evento de onboarding no permitido.");
            _context.Auditorias.Add(Crear(accion, entidad, entidadId, actor, null));
        }

        // Ciclo de vida del autorregistro. La entidad es la Persona (sólo su Id): la traza subsiste aunque
        // la Persona y la fila de AutorregistrosCliente se eliminen. Sin correo, DNI, token ni nombre.
        internal void RegistrarAutorregistro(string accion, int personaId, string? descripcion = null)
        {
            if (accion is not ("AUTORREGISTRO_RECORDATORIO_ENVIADO" or "AUTORREGISTRO_RECORDATORIO_ENVIO_FALLIDO" or
                "AUTORREGISTRO_ACTIVADO" or "AUTORREGISTRO_VENCIDO" or "AUTORREGISTRO_ELIMINADO" or "AUTORREGISTRO_VENCIDO_CONSERVADO"))
                throw new ArgumentException("Evento de autorregistro no permitido.");
            _context.Auditorias.Add(Crear(accion, "Persona", personaId, null, descripcion));
        }

        public async Task<Models.DTOs.ServiceResult<Models.ViewModels.AuditoriaPaginaViewModel>> ConsultarAsync(
            int usuarioId, Models.ViewModels.AuditoriaFiltroViewModel filtro)
        {
            if (!await _permisos.TienePermisoAsync(usuarioId, "AUDITORIA_VER"))
                return Models.DTOs.ServiceResult<Models.ViewModels.AuditoriaPaginaViewModel>.Error("Acceso denegado.");
            var errores = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
            if (!System.ComponentModel.DataAnnotations.Validator.TryValidateObject(filtro,
                new System.ComponentModel.DataAnnotations.ValidationContext(filtro), errores, true))
                return Models.DTOs.ServiceResult<Models.ViewModels.AuditoriaPaginaViewModel>.Error("Filtros inválidos.");
            var query = Filtrar(_context.Auditorias.AsNoTracking(), filtro);
            var total = await query.CountAsync();
            var paginas = Math.Max(1, (int)Math.Ceiling(total / 25d));
            filtro.Pagina = Math.Clamp(filtro.Pagina, 1, paginas);
            var registros = await Proyectar(Paginar(query, filtro.Pagina)).ToListAsync();
            await CompletarNombresDePersonasAsync(registros);
            return Models.DTOs.ServiceResult<Models.ViewModels.AuditoriaPaginaViewModel>.Ok(
                new() { Filtro = filtro, Total = total, Registros = registros });
        }

        internal static IQueryable<Auditoria> Filtrar(IQueryable<Auditoria> query, Models.ViewModels.AuditoriaFiltroViewModel filtro)
        {
            if (filtro.Desde.HasValue) { var desde = filtro.Desde.Value.Date; query = query.Where(a => (a.FechaUtc ?? a.Fecha) >= desde); }
            if (filtro.Hasta.HasValue && filtro.Hasta.Value.Date < DateTime.MaxValue.Date)
            { var fin = filtro.Hasta.Value.Date.AddDays(1); query = query.Where(a => (a.FechaUtc ?? a.Fecha) < fin); }
            if (filtro.UsuarioId.HasValue) query = query.Where(a => a.UsuarioId == filtro.UsuarioId);
            if (!string.IsNullOrWhiteSpace(filtro.Accion))
            { var accion = filtro.Accion.Trim(); query = query.Where(a => a.Accion == accion); }
            if (!string.IsNullOrWhiteSpace(filtro.Modulo))
            {
                var codigos = Models.ViewModels.CatalogoAuditoria.Codigos(filtro.Modulo);
                query = query.Where(a => codigos.Contains(a.Accion));
            }
            if (!string.IsNullOrWhiteSpace(filtro.Entidad)) query = query.Where(a => a.Entidad == filtro.Entidad);
            if (filtro.EntidadId.HasValue) query = query.Where(a => a.EntidadId == filtro.EntidadId);
            if (!string.IsNullOrWhiteSpace(filtro.Resultado)) query = query.Where(a => a.Resultado == filtro.Resultado);
            return query;
        }

        internal static IQueryable<Auditoria> Paginar(IQueryable<Auditoria> query, int pagina) =>
            query.OrderByDescending(a => a.FechaUtc ?? a.Fecha).ThenByDescending(a => a.Id)
                .Skip((pagina - 1) * Models.ViewModels.AuditoriaPaginaViewModel.TamanoPagina)
                .Take(Models.ViewModels.AuditoriaPaginaViewModel.TamanoPagina);

        private static IQueryable<Models.ViewModels.AuditoriaConsultaViewModel> Proyectar(IQueryable<Auditoria> query) =>
            query.Select(a => new Models.ViewModels.AuditoriaConsultaViewModel
            {
                Id = a.Id, UsuarioId = a.UsuarioId, Fecha = a.Fecha,
                Actor = a.Usuario == null ? null : a.Usuario.Username,
                Accion = a.Accion, Entidad = a.Entidad, EntidadId = a.EntidadId, Descripcion = a.Descripcion,
                SesionAuditoriaId = a.SesionAuditoriaId, FechaUtc = a.FechaUtc, Resultado = a.Resultado
            });

        public async Task<Models.DTOs.ServiceResult<Models.ViewModels.AuditoriaConsultaViewModel>> DetalleAsync(int usuarioId, int id)
        {
            if (!await _permisos.TienePermisoAsync(usuarioId, "AUDITORIA_VER"))
                return Models.DTOs.ServiceResult<Models.ViewModels.AuditoriaConsultaViewModel>.Error("Acceso denegado.");
            var detalle = await Proyectar(_context.Auditorias.AsNoTracking().Where(a => a.Id == id)).SingleOrDefaultAsync();
            if (detalle != null) await CompletarNombresDePersonasAsync(new[] { detalle });
            return new Models.DTOs.ServiceResult<Models.ViewModels.AuditoriaConsultaViewModel>
            { Exitoso = true, Data = detalle };
        }

        // Presentación: nombre ACTUAL de la persona afectada, en una única consulta por página (sin N+1). No toca el registro
        // histórico ni su DVH; si la persona ya no existe, la vista conserva sólo el identificador.
        private async Task CompletarNombresDePersonasAsync(IReadOnlyCollection<Models.ViewModels.AuditoriaConsultaViewModel> filas)
        {
            var ids = filas.Where(f => f.Entidad == "Persona" && f.EntidadId.HasValue).Select(f => f.EntidadId!.Value).Distinct().ToList();
            if (ids.Count == 0) return;
            var nombres = await _context.Personas.AsNoTracking().Where(p => ids.Contains(p.Id))
                .Select(p => new { p.Id, p.Nombre, p.Apellido }).ToListAsync();
            var porId = nombres.ToDictionary(p => p.Id, p => (p.Nombre + " " + p.Apellido).Trim());
            foreach (var f in filas)
                if (f.Entidad == "Persona" && f.EntidadId.HasValue && porId.TryGetValue(f.EntidadId.Value, out var n)) f.PersonaNombreActual = n;
        }

        // Campos explícitos: nunca serializar una entidad ni incluir identificadores personales del vehículo.
        internal string? DescribirCambios(object entidad)
        {
            var permitidos = entidad switch
            {
                Marca => new[] { "Nombre", "Activo" },
                Modelo => new[] { "Nombre", "MarcaId", "Activo" },
                Vehiculo => new[] { "MarcaId", "ModeloId", "Anio", "Kilometraje", "Activo" },
                _ => throw new ArgumentException("Entidad no admitida.")
            };
            _context.ChangeTracker.DetectChanges();
            var entry = _context.Entry(entidad);
            var cambios = permitidos.Select(n => entry.Property(n)).Where(p => p.IsModified)
                .Select(p => $"{p.Metadata.Name}: {p.OriginalValue} -> {p.CurrentValue}.").ToList();
            // Para textos libres e identificadores del vehículo, sólo registrar el nombre del campo.
            if (entidad is Vehiculo)
                cambios.AddRange(new[] { "Patente", "Vin", "MarcaManual", "ModeloManual", "Color", "Motor", "Version" }
                    .Where(n => entry.Property(n).IsModified).Select(n => $"{n}: modificado."));
            return cambios.Count == 0 ? null : string.Join(" ", cambios);
        }

        internal async Task GuardarCambioAsync(object entidad, string accion, int actor, bool nueva)
        {
            if (ObtenerActor() != actor || actor <= 0)
                throw new UnauthorizedAccessException("La identidad de auditoría no coincide con el solicitante.");
            var descripcion = nueva ? null : DescribirCambios(entidad);
            if (!nueva && descripcion == null) return;
            // Reutilizar una transacción del caller; si no existe, proteger ambos SaveChanges.
            await using var tx = _context.Database.CurrentTransaction == null
                ? await _context.Database.BeginTransactionAsync() : null;
            if (nueva) await _context.SaveChangesAsync(); // Obtiene el ID sin confirmar la transacción.
            var id = (int)_context.Entry(entidad).Property("Id").CurrentValue!;
            RegistrarOperacion(accion, entidad.GetType().Name, id, actor, descripcion);
            await _context.SaveChangesAsync();
            if (tx != null) await tx.CommitAsync();
        }

        // Denegaciones reales de [Permiso] en el borde HTTP (no las consultas de menú/vista). Un evento por
        // usuario y destino cada 60 s para acotar el crecimiento; el fallo de auditoría nunca altera la denegación.
        private static readonly Dictionary<(int, string), DateTime> UltimasDenegaciones = new();
        internal static readonly TimeSpan VentanaDenegaciones = TimeSpan.FromSeconds(60);
        private static DateTime _ultimaPodaDenegaciones = DateTime.MinValue;
        public static Func<DateTime> RelojDenegaciones = () => DateTime.UtcNow;

        public async Task RegistrarAccesoDenegadoAsync(int actor, string destino, IEnumerable<string> patentesRequeridas)
        {
            var clave = (actor, destino.Length > 80 ? destino[..80] : destino);
            var reservada = false;
            try
            {
                var ahora = RelojDenegaciones();
                // Reserva atómica: solicitudes simultáneas del mismo usuario y destino emiten un único evento por ventana.
                lock (UltimasDenegaciones)
                {
                    // Poda una vez por ventana: el diccionario sólo retiene claves (usuario, destino) de la última ventana,
                    // de modo que no crece sin límite en una ejecución prolongada ni se recorre en cada denegación.
                    if (ahora - _ultimaPodaDenegaciones >= VentanaDenegaciones || ahora < _ultimaPodaDenegaciones)
                    {
                        _ultimaPodaDenegaciones = ahora;
                        foreach (var k in UltimasDenegaciones.Where(x => ahora - x.Value >= VentanaDenegaciones || x.Value > ahora).Select(x => x.Key).ToList())
                            UltimasDenegaciones.Remove(k);
                    }
                    if (UltimasDenegaciones.TryGetValue(clave, out var previa) && ahora - previa < VentanaDenegaciones) return;
                    UltimasDenegaciones[clave] = ahora;
                    reservada = true;
                }
                await using var scope = _scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<MecaniCarContext>();
                if (!await db.Usuarios.AsNoTracking().AnyAsync(u => u.Id == actor)) return;
                db.Auditorias.Add(Crear("ACCESO_DENEGADO", "Autorizacion", null, actor,
                    $"Acceso denegado a {clave.Item2}. Requiere: {string.Join(" o ", patentesRequeridas)}."));
                await db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                // Si no se pudo auditar, liberar la reserva para que la próxima denegación sí se intente registrar.
                if (reservada) lock (UltimasDenegaciones) UltimasDenegaciones.Remove(clave);
                _logger.LogError("No se pudo registrar ACCESO_DENEGADO. Tipo de error: {Tipo}.", ex.GetType().Name);
            }
        }

        private async Task RegistrarSesionAsync(string accion, int? actor)
        {
            try
            {
                if (accion != "LOGIN_FALLIDO" && !actor.HasValue)
                    throw new UnauthorizedAccessException("El evento requiere una identidad autenticada.");

                // Contexto independiente: no confirma entidades rastreadas por la operación HTTP.
                await using var scope = _scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<MecaniCarContext>();
                if (actor.HasValue && !await db.Usuarios.AsNoTracking().AnyAsync(u => u.Id == actor))
                    throw new InvalidOperationException("El actor ya no existe.");
                db.Auditorias.Add(Crear(accion, "Sesion", null, actor,
                    accion == "LOGIN_FALLIDO" ? "Intento de autenticación rechazado." : null));
                await db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                // No volcar excepciones SQL ni datos de la petición, que podrían contener secretos.
                _logger.LogError("No se pudo registrar {Accion} en auditoría. Tipo de error: {Tipo}.",
                    accion, ex.GetType().Name);
            }
        }

        private static Auditoria Crear(string accion, string entidad, int? entidadId,
            int? actor, string? descripcion)
        {
            if (string.IsNullOrWhiteSpace(accion) || accion.Length > 100 ||
                string.IsNullOrWhiteSpace(entidad) || entidad.Length > 100 ||
                descripcion?.Length > 2000)
                throw new ArgumentException("Datos de auditoría inválidos.");
            var utc = DateTime.UtcNow;
            return new Auditoria
            {
                UsuarioId = actor, Accion = accion, Entidad = entidad,
                EntidadId = entidadId, Descripcion = descripcion, Fecha = utc.ToLocalTime(), FechaUtc = utc,
                Resultado = accion is "LOGIN_FALLIDO" or "ACCESO_DENEGADO" || accion.EndsWith("_RECHAZADO", StringComparison.Ordinal) || accion.EndsWith("_RECHAZADA", StringComparison.Ordinal)
                    ? "Rechazado" : accion.EndsWith("ENVIO_FALLIDO", StringComparison.Ordinal) ? "Fallo" : "Exito"
            };
        }
    }
}
