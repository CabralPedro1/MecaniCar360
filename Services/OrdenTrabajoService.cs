using MecaniCar360.Models.ViewModels;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using MecaniCar360.Patterns.State;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services
{
    public class OrdenTrabajoService
    {
        private readonly MecaniCarContext _context;
        private readonly NotificacionService _notificaciones;
        private readonly AuditoriaService _auditoria;
        private readonly OrdenStateService _ordenStateService;
        private readonly PermisoService _permisoService;
        private readonly DiagnosticoService _diagnosticoService;
        private readonly AvisosClienteService? _avisos;

        public OrdenTrabajoService(
            MecaniCarContext context,
            OrdenStateService ordenStateService,
            PermisoService permisoService,
            DiagnosticoService diagnosticoService, AuditoriaService auditoria, NotificacionService notificaciones,
            AvisosClienteService? avisos = null)
        {
            _avisos = avisos;
            _context = context;
            _notificaciones = notificaciones;
            _auditoria = auditoria;
            _ordenStateService = ordenStateService;
            _permisoService = permisoService;
            _diagnosticoService = diagnosticoService;
        }


        // =====================================================
        // CONSULTAS
        // =====================================================

        // -----------------------------------------------------
        // TODAS LAS ÓRDENES
        // ORDEN_VER; el mecánico no administrador sólo ve sus asignadas.
        // -----------------------------------------------------

        public async Task<ServiceResult<List<OrdenTrabajo>>>
            ObtenerTodasAsync(int usuarioSolicitanteId)
        {
            var usuario = await ObtenerUsuarioAutorizadoAsync(
                usuarioSolicitanteId, "ORDEN_VER");

            if (usuario == null)
                return ServiceResult<List<OrdenTrabajo>>.Error(
                    "Usuario inactivo o sin permisos para esta operación.");

            var personaId = usuario.PersonaId;

            var limitarAlMecanico =
                !await _permisoService.EsAdministradorAsync(usuarioSolicitanteId) &&
                await EsMecanicoActivoAsync(personaId);

            var ordenes =
                await _context.OrdenesTrabajo
                    .AsNoTracking().Include(o => o.HistorialEstados)
                    .Include(o => o.IngresoVehiculo)
                        .ThenInclude(i => i.Vehiculo)
                            .ThenInclude(v => v!.Marca)

                    .Include(o => o.IngresoVehiculo)
                        .ThenInclude(i => i.Vehiculo)
                            .ThenInclude(v => v!.Modelo)

                    .Include(o => o.IngresoVehiculo)
                        .ThenInclude(i => i.Turno)
                            .ThenInclude(t => t.Cliente)

                    .Include(o => o.Mecanico)

                    .Where(o => !limitarAlMecanico || o.MecanicoId == personaId)
                    .OrderByDescending(o => o.FechaInicio)

                    .ToListAsync();

            return ServiceResult<List<OrdenTrabajo>>.Ok(
                ordenes);
        }


        /// Página del listado general, con el mismo alcance que ObtenerTodasAsync.
        public async Task<ServiceResult<Pagina<OrdenTrabajo>>> ObtenerPaginaAsync(
            int usuarioSolicitanteId, string? busqueda, string? filtro, int pagina)
        {
            var usuario = await ObtenerUsuarioAutorizadoAsync(usuarioSolicitanteId, "ORDEN_VER");
            if (usuario == null)
                return ServiceResult<Pagina<OrdenTrabajo>>.Error("Usuario inactivo o sin permisos para esta operación.");
            var personaId = usuario.PersonaId;
            var limitar = !await _permisoService.EsAdministradorAsync(usuarioSolicitanteId) && await EsMecanicoActivoAsync(personaId);
            filtro = filtro is "activas" or "cerradas" ? filtro : null;

            var consulta = _context.OrdenesTrabajo.AsNoTracking().Where(o => !limitar || o.MecanicoId == personaId);
            if (filtro != null)
            {
                var cerradas = filtro == "cerradas";
                consulta = consulta.Where(o => (o.FechaFin != null || o.EstadoActual == EstadoOrden.Finalizado || o.EstadoActual == EstadoOrden.Entregado) == cerradas);
            }
            foreach (var palabra in Pagina<OrdenTrabajo>.Palabras(busqueda))
            {
                var numero = int.TryParse(palabra.TrimStart('#'), out var n) ? n : 0;
                consulta = consulta.Where(o => o.Id == numero ||
                    o.IngresoVehiculo.Vehiculo.Patente.Contains(palabra) ||
                    (o.IngresoVehiculo.Turno.Cliente.Nombre ?? "").Contains(palabra) ||
                    (o.IngresoVehiculo.Turno.Cliente.Apellido ?? "").Contains(palabra) ||
                    (o.IngresoVehiculo.Vehiculo.Marca != null && o.IngresoVehiculo.Vehiculo.Marca.Nombre.Contains(palabra)) ||
                    (o.IngresoVehiculo.Vehiculo.Modelo != null && o.IngresoVehiculo.Vehiculo.Modelo.Nombre.Contains(palabra)));
            }
            return ServiceResult<Pagina<OrdenTrabajo>>.Ok(await Pagina<OrdenTrabajo>.CrearAsync(consulta
                .Include(o => o.HistorialEstados).Include(o => o.Mecanico)
                .Include(o => o.IngresoVehiculo).ThenInclude(i => i.Vehiculo).ThenInclude(v => v!.Marca)
                .Include(o => o.IngresoVehiculo).ThenInclude(i => i.Vehiculo).ThenInclude(v => v!.Modelo)
                .Include(o => o.IngresoVehiculo).ThenInclude(i => i.Turno).ThenInclude(t => t.Cliente)
                .OrderByDescending(o => o.FechaInicio).ThenByDescending(o => o.Id), pagina, busqueda, filtro));
        }


        // -----------------------------------------------------
        // OBTENER UNA ORDEN
        // ADMIN puede ver cualquiera.
        // MECÁNICO solo las asignadas a él.
        // -----------------------------------------------------

        public async Task<ServiceResult<OrdenTrabajo>>
            ObtenerPorIdAsync(
                int id,
                int usuarioSolicitanteId)
        {
            var usuario = await ObtenerUsuarioAutorizadoAsync(
                usuarioSolicitanteId, "ORDEN_VER_DETALLE");

            if (usuario == null)
                return ServiceResult<OrdenTrabajo>.Error(
                    "Usuario inactivo o sin permisos para esta operación.");

            var personaId = usuario.PersonaId;

            var orden =
                await ObtenerOrdenCompletaAsync(id);

            if (orden == null)
            {
                return ServiceResult<OrdenTrabajo>.Error(
                    "Orden de trabajo no encontrada.");
            }

            bool esAdmin =
                await _permisoService.EsAdministradorAsync(usuarioSolicitanteId);

            bool esMecanico =
                await EsMecanicoActivoAsync(personaId);

            if (esAdmin)
            {
                return await CompletarDiagnosticoVisibleAsync(orden, usuarioSolicitanteId);
            }

            if (esMecanico)
            {
                if (orden.MecanicoId != personaId &&
                    !(orden.MecanicoId == null &&
                      orden.EstadoActual == EstadoOrden.Pendiente &&
                      !orden.FechaFin.HasValue))
                {
                    return ServiceResult<OrdenTrabajo>.Error(
                        "No tiene acceso a esta orden de trabajo.");
                }

                return await CompletarDiagnosticoVisibleAsync(orden, usuarioSolicitanteId);
            }

            return await CompletarDiagnosticoVisibleAsync(orden, usuarioSolicitanteId);
        }


        // -----------------------------------------------------
        // ÓRDENES PENDIENTES DISPONIBLES
        //
        // Pensado para que el MECÁNICO pueda ver
        // órdenes que todavía puede tomar.
        // -----------------------------------------------------

        public async Task<ServiceResult<List<OrdenTrabajo>>>
            ObtenerPendientesAsync(int usuarioSolicitanteId, int? limite = null)
        {
            var usuario = await ObtenerUsuarioAutorizadoAsync(
                usuarioSolicitanteId, "ORDEN_VER");

            if (usuario == null)
                return ServiceResult<List<OrdenTrabajo>>.Error(
                    "Usuario inactivo o sin permisos para esta operación.");

            var consulta =
                _context.OrdenesTrabajo
                    .AsNoTracking().Include(o => o.HistorialEstados)

                    .Include(o => o.IngresoVehiculo)
                        .ThenInclude(i => i.Vehiculo)
                            .ThenInclude(v => v!.Marca)

                    .Include(o => o.IngresoVehiculo)
                        .ThenInclude(i => i.Vehiculo)
                            .ThenInclude(v => v!.Modelo)

                    .Include(o => o.IngresoVehiculo)
                        .ThenInclude(i => i.Turno)
                            .ThenInclude(t => t.Cliente)

                    .Where(o =>
                        o.EstadoActual ==
                            EstadoOrden.Pendiente &&

                        o.FechaFin == null &&

                        o.MecanicoId == null)

                    .OrderBy(o => o.FechaInicio).ThenBy(o => o.Id);

            var ordenes = limite.HasValue
                ? await consulta.Take(limite.Value).ToListAsync()
                : await consulta.ToListAsync();

            return ServiceResult<List<OrdenTrabajo>>.Ok(
                ordenes);
        }


        // -----------------------------------------------------
        // ÓRDENES DE UN MECÁNICO
        //
        // ADMIN puede consultar cualquier mecánico.
        // MECÁNICO solo puede consultar sus propias órdenes.
        // -----------------------------------------------------

        public async Task<ServiceResult<List<OrdenTrabajo>>>
            ObtenerDeMecanicoAsync(
                int mecanicoId,
                int usuarioSolicitanteId)
        {
            var usuario = await ObtenerUsuarioAutorizadoAsync(
                usuarioSolicitanteId, "ORDEN_VER");

            if (usuario == null)
                return ServiceResult<List<OrdenTrabajo>>.Error(
                    "Usuario inactivo o sin permisos para esta operación.");

            var personaSolicitanteId = usuario.PersonaId;

            bool esAdmin =
                await _permisoService.EsAdministradorAsync(usuarioSolicitanteId);

            bool esMecanicoSolicitante =
                await EsMecanicoActivoAsync(
                    personaSolicitanteId);

            if (!esAdmin)
            {
                if (!esMecanicoSolicitante ||
                    mecanicoId != personaSolicitanteId)
                {
                    return ServiceResult<List<OrdenTrabajo>>.Error(
                        "No tiene acceso a las órdenes de este mecánico.");
                }
            }

            if (!await EsMecanicoActivoAsync(mecanicoId))
            {
                return ServiceResult<List<OrdenTrabajo>>.Error(
                    "El mecánico indicado no está activo.");
            }

            var ordenes =
                await _context.OrdenesTrabajo
                    .AsNoTracking().Include(o => o.HistorialEstados)

                    .Include(o => o.IngresoVehiculo)
                        .ThenInclude(i => i.Vehiculo)
                            .ThenInclude(v => v!.Marca)

                    .Include(o => o.IngresoVehiculo)
                        .ThenInclude(i => i.Vehiculo)
                            .ThenInclude(v => v!.Modelo)

                    .Include(o => o.IngresoVehiculo)
                        .ThenInclude(i => i.Turno)
                            .ThenInclude(t => t.Cliente)

                    .Where(o =>
                        o.MecanicoId == mecanicoId &&
                        o.FechaFin == null &&
                        o.EstadoActual != EstadoOrden.Finalizado)

                    .OrderBy(o => o.FechaInicio)

                    .ToListAsync();

            return ServiceResult<List<OrdenTrabajo>>.Ok(
                ordenes);
        }


        // =====================================================
        // MECÁNICOS
        // =====================================================

        public async Task<ServiceResult<List<Persona>>>
            ObtenerMecanicosDisponiblesAsync(
                int usuarioSolicitanteId)
        {
            var usuario = await ObtenerUsuarioAutorizadoAsync(
                usuarioSolicitanteId, "ORDEN_ASIGNAR_MECANICO");

            if (usuario == null)
                return ServiceResult<List<Persona>>.Error(
                    "Usuario inactivo o sin permisos para esta operación.");

            var mecanicos =
                await _context.PersonaRoles

                    .Include(pr => pr.Persona)
                    .Include(pr => pr.Rol)

                    .Where(pr => pr.Persona.Activo)
                    .Where(Helpers.ElegibilidadTecnica.RolTecnicoVigente)

                    .Select(pr => pr.Persona)

                    .Distinct()

                    .OrderBy(p => p.Apellido)
                    .ThenBy(p => p.Nombre)

                    .ToListAsync();

            return ServiceResult<List<Persona>>.Ok(
                mecanicos);
        }


        // =====================================================
        // ASIGNAR MECÁNICO
        // ORDEN_ASIGNAR_MECANICO; destinatario elegible como mecánico.
        // =====================================================

        private static IQueryable<Usuario> AdministradoresParaAsignacion(IQueryable<Usuario> usuarios) =>
            usuarios.Where(u => u.Activo && u.Persona.Activo && u.Persona.Roles.Any(r =>
                r.FechaBaja == null && r.Rol.Activo && r.Rol.Nombre == RolesSistema.ADMIN));

        public async Task<ServiceResult>
            AsignarMecanicoAsync(
                int ordenTrabajoId,
                int mecanicoId,
                int usuarioSolicitanteId)
        {
            var usuario = await ObtenerUsuarioAutorizadoAsync(
                usuarioSolicitanteId, "ORDEN_ASIGNAR_MECANICO");

            if (usuario == null || !await AdministradoresParaAsignacion(_context.Usuarios.AsNoTracking())
                .AnyAsync(u => u.Id == usuarioSolicitanteId))
                return ServiceResult.Error(
                    "Usuario inactivo o sin permisos para esta operación.");

            await using var tx = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            try
            {
                if (!await AdministradoresParaAsignacion(_context.Usuarios.AsNoTracking())
                    .AnyAsync(u => u.Id == usuarioSolicitanteId))
                    return ServiceResult.Error("Usuario inactivo o sin permisos para esta operación.");

                var orden = await _context.OrdenesTrabajo.FromSqlInterpolated(
                    $"SELECT * FROM [OrdenesTrabajo] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {ordenTrabajoId}").FirstOrDefaultAsync();
                if (orden != null) await _context.Entry(orden).ReloadAsync();

                if (orden == null)
                {
                    return ServiceResult.Error(
                        "Orden de trabajo no encontrada.");
                }

                if (orden.FechaFin.HasValue ||
                    orden.EstadoActual == EstadoOrden.Finalizado ||
                    orden.EstadoActual == EstadoOrden.Entregado)
                {
                    return ServiceResult.Error(
                        "La orden de trabajo ya finalizó.");
                }

                if (!await EsMecanicoActivoAsync(
                        mecanicoId))
                {
                    return ServiceResult.Error(
                        "La persona seleccionada no es un mecánico activo.");
                }

                if (orden.MecanicoId.HasValue &&
                    orden.MecanicoId.Value != mecanicoId)
                {
                    return ServiceResult.Error(
                        "La orden ya está asignada a otro mecánico.");
                }

                if (orden.MecanicoId == mecanicoId) return ServiceResult.Ok("El mecánico ya estaba asignado.");
                await _notificaciones.AgregarAsync(mecanicoId, "Nueva orden asignada", $"Orden #{orden.Id} asignada.", TipoRecursoNotificacion.OrdenTrabajo, orden.Id);
                orden.MecanicoId =
                    mecanicoId;
                await AvanzarServicioAceptadoAsync(orden, usuarioSolicitanteId);

                _auditoria.RegistrarOperacion("MECANICO_ASIGNADO", "OrdenTrabajo", orden.Id, usuarioSolicitanteId, $"Mecánico #{orden.MecanicoId}.");
                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult.Ok(
                    "Mecánico asignado correctamente.");
            }
            catch
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                throw;
            }
        }


        // =====================================================
        // TOMAR ORDEN
        // MECÁNICO
        // =====================================================

        public async Task<ServiceResult>
            TomarOrdenAsync(
                int ordenTrabajoId,
                int usuarioSolicitanteId)
        {
            var usuario = await ObtenerUsuarioAutorizadoAsync(
                usuarioSolicitanteId, "ORDEN_MODIFICAR");

            if (usuario == null)
                return ServiceResult.Error(
                    "Usuario inactivo o sin permisos para esta operación.");

            var mecanicoId = usuario.PersonaId;

            if (!await EsMecanicoActivoAsync(
                    mecanicoId))
            {
                return ServiceResult.Error(
                    "La persona seleccionada no es un mecánico activo.");
            }

            // Adquirir el bloqueo de integridad antes de leer la disponibilidad,
            // en el mismo orden que la asignacion administrativa.
            await using var tx = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var orden = await _context.OrdenesTrabajo.FromSqlInterpolated(
                $"SELECT * FROM [OrdenesTrabajo] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {ordenTrabajoId}").FirstOrDefaultAsync();
            if (orden != null) await _context.Entry(orden).ReloadAsync();

            if (orden == null)
            {
                return ServiceResult.Error(
                    "Orden de trabajo no encontrada.");
            }

            if (orden.FechaFin.HasValue)
            {
                return ServiceResult.Error(
                    "La orden ya fue finalizada.");
            }

            if (orden.MecanicoId.HasValue)
            {
                if (orden.MecanicoId.Value ==
                    mecanicoId)
                {
                    return ServiceResult.Ok(
                        "La orden ya está asignada a este mecánico.");
                }

                return ServiceResult.Error(
                    "La orden ya fue tomada por otro mecánico.");
            }

            if (orden.EstadoActual !=
                EstadoOrden.Pendiente)
            {
                return ServiceResult.Error(
                    "La orden no se encuentra disponible para ser tomada.");
            }

            orden.MecanicoId =
                mecanicoId;
            await AvanzarServicioAceptadoAsync(orden, usuarioSolicitanteId);

            _auditoria.RegistrarOperacion("ORDEN_TOMADA", "OrdenTrabajo", orden.Id, usuarioSolicitanteId, $"Mecánico #{orden.MecanicoId}.");
            await _context.SaveChangesAsync();

            await tx.CommitAsync();

            return ServiceResult.Ok(
                "Orden tomada correctamente.");
        }


        // =====================================================
        // INICIAR REPARACIÓN
        // MECÁNICO
        // =====================================================

        public async Task<ServiceResult>
            IniciarReparacionAsync(
                int ordenTrabajoId,
                int usuarioSolicitanteId)
        {
            var usuario = await ObtenerUsuarioAutorizadoAsync(
                usuarioSolicitanteId, "ORDEN_CAMBIAR_ESTADO");

            if (usuario == null)
                return ServiceResult.Error(
                    "Usuario inactivo o sin permisos para esta operación.");

            var mecanicoId = usuario.PersonaId;

            var esAdmin = await _permisoService.EsAdministradorAsync(usuarioSolicitanteId);

            await using var transaction = await _context.Database
                .BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var orden = await _context.OrdenesTrabajo.FromSqlInterpolated(
                $"SELECT * FROM [OrdenesTrabajo] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {ordenTrabajoId}")
                .FirstOrDefaultAsync();
            if (orden != null) await _context.Entry(orden).ReloadAsync();

            if (orden == null || _context.Entry(orden).State == EntityState.Detached)
            {
                return ServiceResult.Error(
                    "Orden de trabajo no encontrada.");
            }

            if (orden.FechaFin.HasValue)
            {
                return ServiceResult.Error(
                    "La orden ya finalizó.");
            }

            if (!orden.MecanicoId.HasValue)
                return ServiceResult.Error("La orden debe tener un mecánico asignado.");

            if (!esAdmin &&
                (!await EsMecanicoActivoAsync(mecanicoId) ||
                 orden.MecanicoId != mecanicoId))
            {
                return ServiceResult.Error(
                    "La orden no está asignada a este mecánico.");
            }

            if (orden.EstadoActual !=
                EstadoOrden.Aprobado)
            {
                return ServiceResult.Error(
                    "La orden debe estar aprobada para iniciar la reparación.");
            }

            if (!await TienePresupuestoVigenteAprobadoAsync(ordenTrabajoId))
                return ServiceResult.Error(
                    "No se puede iniciar la reparación porque no existe una versión aprobada del presupuesto.");

            // =====================================
            // STATE PATTERN
            // =====================================

            _ordenStateService.CambiarEstado(
                orden,
                EstadoOrden.EnReparacion);

            var historial =
                orden.HistorialEstados.LastOrDefault();

            if (historial != null)
            {
                // El modelo actual no registra un actor administrativo.
                historial.MecanicoId =
                    esAdmin ? null : mecanicoId;
            }

            var descartada = await DescartarReduccionesPendientesAsync(orden.Id, usuarioSolicitanteId);
            _auditoria.RegistrarOperacion("ORDEN_INICIADA", "OrdenTrabajo", orden.Id, usuarioSolicitanteId);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return ServiceResult.Ok(descartada
                ? "Reparación iniciada. Se descartó una modificación pendiente del presupuesto que reducía lo ya aprobado; el cliente fue notificado."
                : "Reparación iniciada correctamente.");
        }


        // =====================================================
        // FINALIZAR REPARACIÓN
        // MECÁNICO
        // =====================================================

        public async Task<ServiceResult>
            FinalizarAsync(
                int ordenTrabajoId,
                int usuarioSolicitanteId,
                int? horasReales = null)
        {
            var usuario = await ObtenerUsuarioAutorizadoAsync(
                usuarioSolicitanteId, "ORDEN_FINALIZAR");

            if (usuario == null)
                return ServiceResult.Error(
                    "Usuario inactivo o sin permisos para esta operación.");

            var mecanicoId = usuario.PersonaId;

            var esAdmin = await _permisoService.EsAdministradorAsync(usuarioSolicitanteId);

            await using var transaction = await _context.Database
                .BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var orden = await _context.OrdenesTrabajo.FromSqlInterpolated(
                $"SELECT * FROM [OrdenesTrabajo] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {ordenTrabajoId}")
                .FirstOrDefaultAsync();
            if (orden != null) await _context.Entry(orden).ReloadAsync();

            if (orden == null || _context.Entry(orden).State == EntityState.Detached)
            {
                return ServiceResult.Error(
                    "Orden de trabajo no encontrada.");
            }

            if (orden.FechaFin.HasValue)
            {
                return ServiceResult.Error(
                    "La orden ya está finalizada.");
            }

            if (!orden.MecanicoId.HasValue)
                return ServiceResult.Error("La orden debe tener un mecánico asignado.");

            if (!esAdmin &&
                (!await EsMecanicoActivoAsync(mecanicoId) ||
                 orden.MecanicoId != mecanicoId))
            {
                return ServiceResult.Error(
                    "La orden no está asignada a este mecánico.");
            }

            if (orden.EstadoActual !=
                EstadoOrden.EnReparacion)
            {
                return ServiceResult.Error(
                    "La orden debe estar en reparación para finalizarla.");
            }

            if (horasReales.HasValue &&
                (horasReales.Value < 0 ||
                 horasReales.Value > 1000))
            {
                return ServiceResult.Error(
                    "Las horas reales no son válidas.");
            }

            if (!await TienePresupuestoVigenteAprobadoAsync(ordenTrabajoId, exigirSinAmpliacionPendiente: true))
                return ServiceResult.Error(
                    "No se puede finalizar la reparación: debe existir una versión aprobada y ninguna ampliación pendiente de decisión.");

            // =====================================
            // STATE PATTERN
            // =====================================

            _ordenStateService.CambiarEstado(
                orden,
                EstadoOrden.Finalizado);

            orden.FechaFin =
                DateTime.Now;

            orden.HorasReales =
                horasReales;

            var historial =
                orden.HistorialEstados.LastOrDefault();

            if (historial != null)
            {
                // El modelo actual no registra un actor administrativo.
                historial.MecanicoId =
                    esAdmin ? null : mecanicoId;
            }

            await _notificaciones.ClienteAsync(orden.Id, "Vehículo listo para retirar", TipoRecursoNotificacion.OrdenPropia, orden.Id);
            await _notificaciones.OrdenFinalizadaAsync(orden.Id);
            _auditoria.RegistrarOperacion("ORDEN_FINALIZADA", "OrdenTrabajo", orden.Id, usuarioSolicitanteId);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return ServiceResult.Ok(
                "Orden de trabajo finalizada correctamente." +
                AvisosClienteService.ParaElEmpleado(_avisos == null ? null : await _avisos.VehiculoParaRetirarAsync(ordenTrabajoId, true)));
        }


        // =====================================================
        // ENTREGAR VEHÍCULO
        //
        // ADMIN o CAJA
        //
        // La autorización del controller deberá utilizar
        // ORDEN_ENTREGAR.
        // =====================================================

        public async Task<ServiceResult>
            EntregarAsync(
                int ordenTrabajoId,
                int usuarioSolicitanteId)
        {
            var usuario = await ObtenerUsuarioAutorizadoAsync(
                usuarioSolicitanteId, "ORDEN_ENTREGAR");

            if (usuario == null)
                return ServiceResult.Error(
                    "Usuario inactivo o sin permisos para esta operación.");

            await using var transaction =
                await _context.Database
                    .BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            try
            {
                // Mismo orden de bloqueo que emisión y pago: primero la OT.
                var orden = await _context.OrdenesTrabajo.FromSqlInterpolated(
                    $"SELECT * FROM [OrdenesTrabajo] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {ordenTrabajoId}")
                    .FirstOrDefaultAsync();

                if (orden == null)
                {
                    return ServiceResult.Error(
                        "Orden de trabajo no encontrada.");
                }

                // No validar una instancia que el contexto hubiera cargado antes del bloqueo.
                await _context.Entry(orden).ReloadAsync();

                if (orden.EstadoActual ==
                    EstadoOrden.Entregado)
                {
                    return ServiceResult.Error(
                        "El vehículo ya fue entregado.");
                }

                if (!orden.Estado.AdmiteEntrega)
                {
                    return ServiceResult.Error(
                        "La orden debe estar finalizada o rechazada antes de entregar el vehículo.");
                }

                // =====================================
                // FACTURA
                // =====================================

                var factura = await _context.Facturas.AsNoTracking()
                    .Include(f => f.Pagos)
                    .FirstOrDefaultAsync(f => f.OrdenTrabajoId == orden.Id);

                if (factura == null)
                {
                    return ServiceResult.Error(
                        "No se puede entregar el vehículo porque todavía no existe una factura.");
                }

                if (factura.Estado !=
                    EstadoFactura.Pagada)
                {
                    return ServiceResult.Error(
                        "No se puede entregar el vehículo porque la factura todavía no está pagada.");
                }

                // =====================================
                // PAGO
                // =====================================

                var totalPagado =
                    factura.Pagos
                        .Where(p =>
                            p.Estado ==
                            EstadoPago.Pagado)
                        .Sum(p =>
                            p.Monto);

                if (totalPagado <
                    factura.Total)
                {
                    return ServiceResult.Error(
                        "No se puede entregar el vehículo porque el pago no cubre el total de la factura.");
                }

                // =====================================
                // INGRESO
                // =====================================

                var ingreso = await _context.IngresosVehiculo.FromSqlInterpolated(
                    $"SELECT * FROM [IngresosVehiculo] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {orden.IngresoVehiculoId}")
                    .FirstOrDefaultAsync();

                if (ingreso == null)
                {
                    return ServiceResult.Error(
                        "No se encontró el ingreso del vehículo asociado a la orden.");
                }

                await _context.Entry(ingreso).ReloadAsync();

                if (ingreso.FechaEgreso.HasValue)
                {
                    return ServiceResult.Error(
                        "El vehículo ya posee una fecha de egreso.");
                }

                // =====================================
                // STATE PATTERN
                // =====================================

                _ordenStateService.CambiarEstado(
                    orden,
                    EstadoOrden.Entregado);

                ingreso.FechaEgreso =
                    DateTime.Now;

                await _notificaciones.ClienteAsync(orden.Id, "Vehículo entregado", TipoRecursoNotificacion.SolicitudCalificacion, orden.Id);
                _auditoria.RegistrarOperacion("VEHICULO_ENTREGADO", "OrdenTrabajo", orden.Id, usuarioSolicitanteId);
                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                return ServiceResult.Ok(
                    "Vehículo entregado correctamente.");
            }
            catch
            {
                await transaction.RollbackAsync();
                _context.ChangeTracker.Clear();
                throw;
            }
        }


        // =====================================================
        // OBSERVACIONES
        //
        // ADMIN o MECÁNICO ASIGNADO
        // =====================================================

        public async Task<ServiceResult>
            ActualizarObservacionesAsync(
                int ordenTrabajoId,
                string? observaciones,
                int usuarioSolicitanteId)
        {
            var usuario = await ObtenerUsuarioAutorizadoAsync(
                usuarioSolicitanteId, "ORDEN_MODIFICAR");

            if (usuario == null)
                return ServiceResult.Error(
                    "Usuario inactivo o sin permisos para esta operación.");

            var personaSolicitanteId = usuario.PersonaId;

            var orden =
                await _context.OrdenesTrabajo
                    .FirstOrDefaultAsync(o =>
                        o.Id == ordenTrabajoId);

            if (orden == null)
            {
                return ServiceResult.Error(
                    "Orden de trabajo no encontrada.");
            }

            bool esAdmin =
                await _permisoService.EsAdministradorAsync(usuarioSolicitanteId);

            bool esMecanicoAsignado =
                await EsMecanicoActivoAsync(
                    personaSolicitanteId) &&
                orden.MecanicoId ==
                    personaSolicitanteId;

            if (!esAdmin &&
                !esMecanicoAsignado)
            {
                return ServiceResult.Error(
                    "No tiene permisos para modificar esta orden.");
            }

            if (orden.EstadoActual ==
                EstadoOrden.Entregado)
            {
                return ServiceResult.Error(
                    "No se pueden modificar las observaciones de una orden entregada.");
            }

            orden.Observaciones =
                string.IsNullOrWhiteSpace(
                    observaciones)
                    ? null
                    : observaciones.Trim();

            await _context.SaveChangesAsync();

            return ServiceResult.Ok(
                "Observaciones actualizadas correctamente.");
        }


        // =====================================================
        // COSTO DE DIAGNÓSTICO / REVISIÓN
        // =====================================================

        public async Task<ServiceResult> ActualizarCostoDiagnosticoAsync(
            int ordenTrabajoId, decimal costoDiagnostico, int usuarioSolicitanteId)
        {
            var usuario = await ObtenerUsuarioAutorizadoAsync(usuarioSolicitanteId, "ORDEN_MODIFICAR");
            if (usuario == null) return ServiceResult.Error("No tiene permiso para modificar esta orden.");
            if (costoDiagnostico <= 0 || costoDiagnostico > 9999999999999999.99m ||
                decimal.Round(costoDiagnostico, 2) != costoDiagnostico)
                return ServiceResult.Error("Ingrese un costo positivo con hasta dos decimales.");

            await using var tx = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var orden = await _context.OrdenesTrabajo.FromSqlInterpolated(
                $"SELECT * FROM [OrdenesTrabajo] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {ordenTrabajoId}")
                .FirstOrDefaultAsync();
            if (orden == null) return ServiceResult.Error("Orden no encontrada.");
            await _context.Entry(orden).ReloadAsync();
            if (!await _permisoService.EsAdministradorAsync(usuarioSolicitanteId) &&
                !(orden.MecanicoId == usuario.PersonaId && await EsMecanicoActivoAsync(usuario.PersonaId)))
                return ServiceResult.Error("Sólo el mecánico asignado o ADMIN puede establecer este costo.");
            if (orden.FechaFin.HasValue || !orden.Estado.AdmiteTrabajoTecnico ||
                await _context.Facturas.AnyAsync(f => f.OrdenTrabajoId == orden.Id))
                return ServiceResult.Error("No se puede modificar el costo fuera del trabajo de diagnóstico/reparación o después de facturar.");
            orden.CostoDiagnostico = costoDiagnostico;
            _auditoria.RegistrarOperacion("COSTO_DIAGNOSTICO_MODIFICADO", "OrdenTrabajo", orden.Id, usuarioSolicitanteId);
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return ServiceResult.Ok("Costo de diagnóstico/revisión actualizado.");
        }

        // MÉTODOS PRIVADOS
        public async Task<ServiceResult<List<OrdenTrabajo>>> ObtenerPropiasAsync(int usuarioSolicitanteId, int? limite = null)
        {
            var usuario = await ObtenerUsuarioAutorizadoAsync(usuarioSolicitanteId, "CLIENTE_ORDEN_VER");
            if (usuario == null) return ServiceResult<List<OrdenTrabajo>>.Error("Acceso denegado.");
            var consulta = _context.OrdenesTrabajo.AsNoTracking().Include(o => o.HistorialEstados)
                .Include(o => o.IngresoVehiculo).ThenInclude(i => i.Vehiculo).ThenInclude(v => v.Marca)
                .Include(o => o.IngresoVehiculo).ThenInclude(i => i.Vehiculo).ThenInclude(v => v.Modelo)
                .Where(o => o.IngresoVehiculo.Turno.ClienteId == usuario.PersonaId)
                .OrderByDescending(o => o.FechaInicio).ThenByDescending(o => o.Id);
            var ordenes = limite.HasValue
                ? await consulta.Take(limite.Value).ToListAsync()
                : await consulta.ToListAsync();
            return ServiceResult<List<OrdenTrabajo>>.Ok(ordenes);
        }

        public async Task<ServiceResult<OrdenTrabajo>> ObtenerPropiaAsync(int ordenTrabajoId, int usuarioSolicitanteId)
        {
            var usuario = await ObtenerUsuarioAutorizadoAsync(usuarioSolicitanteId, "CLIENTE_ORDEN_VER");
            if (usuario == null) return ServiceResult<OrdenTrabajo>.Error("Acceso denegado.");
            var orden = await _context.OrdenesTrabajo.AsNoTracking().Include(o => o.HistorialEstados)
                .Include(o => o.IngresoVehiculo).ThenInclude(i => i.Vehiculo).ThenInclude(v => v.Marca)
                .Include(o => o.IngresoVehiculo).ThenInclude(i => i.Vehiculo).ThenInclude(v => v.Modelo)
                .FirstOrDefaultAsync(o =>
                o.Id == ordenTrabajoId && o.IngresoVehiculo.Turno.ClienteId == usuario.PersonaId);
            if (orden == null) return ServiceResult<OrdenTrabajo>.Error("Orden no encontrada.");
            // Consulta propia: sólo descripción actual, sin historial, evidencias ni actores internos.
            orden.Diagnostico = await _context.Diagnosticos.AsNoTracking()
                .Where(d => d.OrdenTrabajoId == orden.Id)
                .Select(d => new Diagnostico { DescripcionActual = d.DescripcionActual })
                .FirstOrDefaultAsync();
            return ServiceResult<OrdenTrabajo>.Ok(orden);
        }

        private async Task<Usuario?> ObtenerUsuarioAutorizadoAsync(
            int usuarioSolicitanteId,
            string patente)
        {
            var usuario = await _context.Usuarios
                .Include(u => u.Persona)
                .FirstOrDefaultAsync(u =>
                    u.Id == usuarioSolicitanteId &&
                    u.Activo && u.Persona.Activo);

            if (usuario == null ||
                !await _permisoService.TienePermisoAsync(usuarioSolicitanteId, patente))
                return null;

            return usuario;
        }


        private async Task<bool>
            EsMecanicoActivoAsync(
                int personaId)
        {
            return await Helpers.ElegibilidadTecnica.EsElegibleAsync(_context, personaId);
        }


        // Una orden pendiente sólo tiene presupuesto aprobado si el cliente ya aceptó el servicio: al tener mecánico
        // queda lista para iniciar la reparación, sin diagnóstico previo.
        private async Task AvanzarServicioAceptadoAsync(OrdenTrabajo orden, int usuarioId)
        {
            if (orden.EstadoActual != EstadoOrden.Pendiente || !await TienePresupuestoVigenteAprobadoAsync(orden.Id)) return;
            _ordenStateService.CambiarEstado(orden, EstadoOrden.Aprobado);
            _auditoria.RegistrarOperacion("CAMBIO_ESTADO_ORDEN", "OrdenTrabajo", orden.Id, usuarioId,
                $"Estado: {EstadoOrden.Pendiente} -> {orden.EstadoActual}; servicio ya aceptado por el cliente.");
        }

        // Al iniciarse la reparación, una versión pendiente enviada antes que reduce el alcance ya aprobado no podrá
        // aprobarse: se registra como rechazada para no bloquear la finalización ni la facturación. El presupuesto
        // vuelve a la versión aprobada vigente.
        private async Task<bool> DescartarReduccionesPendientesAsync(int ordenTrabajoId, int usuarioId)
        {
            var pendiente = await _context.PresupuestoVersiones.Include(v => v.Items).Include(v => v.Presupuesto).ThenInclude(p => p.Items)
                .Where(v => v.Presupuesto.OrdenTrabajoId == ordenTrabajoId && v.Decision == EstadoPresupuestoVersion.Pendiente)
                .OrderByDescending(v => v.NumeroVersion).FirstOrDefaultAsync();
            if (pendiente == null) return false;
            var vigente = await _context.PresupuestoVersiones.AsNoTracking().Include(v => v.Items)
                .Where(v => v.PresupuestoId == pendiente.PresupuestoId && v.NumeroVersion < pendiente.NumeroVersion &&
                    v.Decision == EstadoPresupuestoVersion.Aprobado)
                .OrderByDescending(v => v.NumeroVersion).FirstOrDefaultAsync();
            if (vigente == null ||
                PresupuestoService.ConservaAlcance(
                    vigente.Items.Select(i => new PresupuestoService.LineaAlcance(i.RepuestoId, i.Descripcion, i.Cantidad, i.PrecioUnitario)),
                    pendiente.Items.Select(i => new PresupuestoService.LineaAlcance(i.RepuestoId, i.Descripcion, i.Cantidad, i.PrecioUnitario))))
                return false;
            var ahora = DateTime.Now;
            pendiente.Decision = EstadoPresupuestoVersion.Rechazado;
            pendiente.FechaDecision = ahora;
            pendiente.MotivoRechazo = "Reducía el alcance aprobado y la reparación ya fue iniciada.";
            pendiente.Presupuesto.Estado = EstadoPresupuesto.Aprobado;
            pendiente.Presupuesto.MotivoRechazo = null;
            pendiente.Presupuesto.FechaUltimaModificacion = ahora;
            _context.PresupuestoItems.RemoveRange(pendiente.Presupuesto.Items.ToList());
            pendiente.Presupuesto.Items = vigente.Items.Select(i => new PresupuestoItem
            {
                Descripcion = i.Descripcion, Cantidad = i.Cantidad, PrecioUnitario = i.PrecioUnitario, RepuestoId = i.RepuestoId
            }).ToList();
            pendiente.Presupuesto.Total = vigente.Total;
            _auditoria.RegistrarOperacion("PRESUPUESTO_AMPLIACION_DESCARTADA", "PresupuestoVersion", pendiente.Id, usuarioId,
                $"Orden #{ordenTrabajoId}; versión {pendiente.NumeroVersion} reducía el alcance aprobado.");
            await _notificaciones.ClienteAsync(ordenTrabajoId, "Se descartó una modificación del presupuesto: reducía lo ya aprobado y la reparación comenzó",
                TipoRecursoNotificacion.PresupuestoPropio, ordenTrabajoId);
            return true;
        }

        // Alcance vigente = última versión aprobada. Mientras una ampliación esté pendiente (última versión sin decidir)
        // pueden continuar los trabajos autorizados, pero no cerrarse la reparación; una ampliación rechazada no lo impide.
        private Task<bool> TienePresupuestoVigenteAprobadoAsync(int ordenTrabajoId, bool exigirSinAmpliacionPendiente = false) =>
            _context.Presupuestos.AsNoTracking().AnyAsync(p =>
                p.OrdenTrabajoId == ordenTrabajoId &&
                p.Versiones.Any(v => v.Decision == EstadoPresupuestoVersion.Aprobado) &&
                (!exigirSinAmpliacionPendiente ||
                 p.Versiones.OrderByDescending(v => v.NumeroVersion)
                    .Select(v => (EstadoPresupuestoVersion?)v.Decision).FirstOrDefault() != EstadoPresupuestoVersion.Pendiente));

        private async Task<ServiceResult<OrdenTrabajo>> CompletarDiagnosticoVisibleAsync(
            OrdenTrabajo orden, int usuarioSolicitanteId)
        {
            var resultado = await _diagnosticoService.ObtenerAsync(orden.Id, usuarioSolicitanteId);
            orden.Diagnostico = resultado.Exitoso ? resultado.Data : null;
            // No cargar presupuesto por permiso de orden. La vista obtiene sólo el resumen
            // si el actor posee además permiso de presupuesto y acceso técnico a esta OT.
            orden.Presupuesto = null;
            if (await _permisoService.TienePermisoAsync(usuarioSolicitanteId, "PRESUPUESTO_VER"))
            {
                var usuario = await _context.Usuarios.AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == usuarioSolicitanteId && u.Activo && u.Persona.Activo);
                if (usuario != null && (await _permisoService.EsAdministradorAsync(usuarioSolicitanteId) ||
                    orden.MecanicoId == usuario.PersonaId && await EsMecanicoActivoAsync(usuario.PersonaId)))
                    orden.Presupuesto = await _context.Presupuestos.AsNoTracking()
                        .Where(p => p.OrdenTrabajoId == orden.Id)
                        .Select(p => new Presupuesto
                        {
                            Id = p.Id, OrdenTrabajoId = p.OrdenTrabajoId, Estado = p.Estado,
                            Total = p.Total, FechaUltimaModificacion = p.FechaUltimaModificacion,
                            MotivoRechazo = p.MotivoRechazo
                        }).FirstOrDefaultAsync();
            }
            return ServiceResult<OrdenTrabajo>.Ok(orden);
        }

        private async Task<OrdenTrabajo?>
            ObtenerOrdenCompletaAsync(
                int id)
        {
            return await _context.OrdenesTrabajo
                .AsNoTracking()

                .Include(o => o.IngresoVehiculo)
                    .ThenInclude(i => i.Vehiculo)
                        .ThenInclude(v => v!.Marca)

                .Include(o => o.IngresoVehiculo)
                    .ThenInclude(i => i.Vehiculo)
                        .ThenInclude(v => v!.Modelo)

                .Include(o => o.IngresoVehiculo)
                    .ThenInclude(i => i.Turno)
                        .ThenInclude(t => t.Cliente)

                .Include(o => o.Mecanico)

                .Include(o => o.Factura)
                    .ThenInclude(f => f!.Pagos)

                .Include(o => o.Cierre)
                    .ThenInclude(c => c!.Usuario)

                .Include(o => o.HistorialEstados)
                    .ThenInclude(h => h.Mecanico)

                .FirstOrDefaultAsync(o =>
                    o.Id == id);
        }
    }
}
