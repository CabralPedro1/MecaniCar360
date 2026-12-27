using System.Data;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using MecaniCar360.Models.Enums;
using MecaniCar360.Models.ViewModels;
using MecaniCar360.Patterns.Observer;
using MecaniCar360.Patterns.State;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services
{
    public class PresupuestoService
    {
        private readonly MecaniCarContext _context;
        private readonly NotificacionService _notificaciones;
        private readonly AuditoriaService _auditoria;
        private readonly PermisoService _permisos;
        private readonly StockService _stock;
        private readonly OrdenStateService _estados;
        private readonly OrdenSubject _observer;
        private readonly ILogger<PresupuestoService> _logger;

        public PresupuestoService(MecaniCarContext context, PermisoService permisos,
            StockService stock, OrdenStateService estados, OrdenSubject observer,
            ILogger<PresupuestoService> logger, AuditoriaService auditoria, NotificacionService notificaciones)
        {
            _context = context;
            _notificaciones = notificaciones;
            _auditoria = auditoria;
            _permisos = permisos;
            _stock = stock;
            _estados = estados;
            _observer = observer;
            _logger = logger;
        }

        public async Task<ServiceResult<Presupuesto>> ObtenerAsync(int ordenTrabajoId, int usuarioSolicitanteId)
        {
            var usuario = await UsuarioAutorizadoAsync(usuarioSolicitanteId, "PRESUPUESTO_VER");
            var orden = await OrdenConsultaAsync(ordenTrabajoId);
            if (usuario == null || orden == null || !await TecnicoAsync(orden, usuario))
                return ServiceResult<Presupuesto>.Error("No tiene acceso a este presupuesto.");
            var presupuesto = await _context.Presupuestos.AsNoTracking()
                .Include(p => p.Items)
                .Include(p => p.Historial).ThenInclude(h => h.Mecanico)
                .Include(p => p.Versiones).ThenInclude(v => v.Items)
                .Include(p => p.Versiones).ThenInclude(v => v.Evidencias
                    .Where(e => e.EvidenciaTrabajo.OrdenTrabajoId == ordenTrabajoId))
                    .ThenInclude(e => e.EvidenciaTrabajo)
                .FirstOrDefaultAsync(p => p.OrdenTrabajoId == ordenTrabajoId);
            if (presupuesto == null) return ServiceResult<Presupuesto>.Error("La orden no tiene presupuesto.");
            presupuesto.OrdenTrabajo = orden;
            orden.Evidencias = await _context.Evidencias.AsNoTracking()
                .Where(e => e.OrdenTrabajoId == orden.Id).OrderByDescending(e => e.Fecha).ToListAsync();
            return ServiceResult<Presupuesto>.Ok(presupuesto);
        }

        // Nunca devuelve el borrador ni los ítems editables al cliente.
        public async Task<ServiceResult<PresupuestoVersion>> ObtenerPropioAsync(int ordenTrabajoId, int usuarioSolicitanteId)
        {
            var usuario = await UsuarioAutorizadoAsync(usuarioSolicitanteId, "CLIENTE_PRESUPUESTO_VER");
            var orden = await OrdenConsultaAsync(ordenTrabajoId);
            if (usuario == null || orden == null || !await PropietarioAsync(orden, usuario))
                return ServiceResult<PresupuestoVersion>.Error("No tiene acceso a este presupuesto.");
            var version = await _context.PresupuestoVersiones.AsNoTracking()
                .Include(v => v.Items)
                .Include(v => v.Evidencias.Where(e => e.EvidenciaTrabajo.OrdenTrabajoId == ordenTrabajoId))
                    .ThenInclude(e => e.EvidenciaTrabajo)
                .Include(v => v.Presupuesto)
                .Where(v => v.Presupuesto.OrdenTrabajoId == ordenTrabajoId)
                .OrderByDescending(v => v.NumeroVersion).FirstOrDefaultAsync();
            if (version == null)
                return ServiceResult<PresupuestoVersion>.Error("Todavía no hay una versión enviada.");
            // Sólo contexto de vigencia; no se carga contenido editable.
            version.Presupuesto.OrdenTrabajo = orden;
            version.Presupuesto.Total = version.Total;
            return ServiceResult<PresupuestoVersion>.Ok(version);
        }

        public async Task<ServiceResult<List<PresupuestoPropioResumenViewModel>>> ListarPropiosAsync(int usuarioId)
        {
            var usuario = await UsuarioAutorizadoAsync(usuarioId, "CLIENTE_PRESUPUESTO_VER");
            if (usuario == null)
                return ServiceResult<List<PresupuestoPropioResumenViewModel>>.Error("Acceso denegado.");
            // Sólo snapshots enviados; nunca el borrador ni sus ítems editables.
            var versiones = await _context.PresupuestoVersiones.AsNoTracking()
                .Where(v => v.Presupuesto.OrdenTrabajo.IngresoVehiculo.Turno.ClienteId == usuario.PersonaId &&
                    !v.Presupuesto.Versiones.Any(otra => otra.NumeroVersion > v.NumeroVersion))
                .OrderByDescending(v => v.FechaEnvio)
                .Select(v => new PresupuestoPropioResumenViewModel
                {
                    OrdenTrabajoId = v.Presupuesto.OrdenTrabajoId,
                    Patente = v.Presupuesto.OrdenTrabajo.IngresoVehiculo.Vehiculo.Patente,
                    NumeroVersion = v.NumeroVersion, FechaEnvio = v.FechaEnvio,
                    Total = v.Total, Decision = v.Decision
                }).ToListAsync();
            return ServiceResult<List<PresupuestoPropioResumenViewModel>>.Ok(versiones);
        }

        // El resultado de las operaciones incluye la OT persistida para redirecciones seguras.
        public Task<ServiceResult<PresupuestoOperacion>> CrearAsync(int ordenTrabajoId, int usuarioSolicitanteId) =>
            EjecutarAsync(ordenTrabajoId, async orden =>
            {
                var usuario = await UsuarioAutorizadoAsync(usuarioSolicitanteId, "PRESUPUESTO_CREAR");
                if (usuario == null || !await TecnicoAsync(orden, usuario)) return ErrorAcceso();
                if (!Editable(orden) || orden.EstadoActual != EstadoOrden.Diagnostico)
                    return ErrorEstado();
                if (await _context.Presupuestos.AnyAsync(p => p.OrdenTrabajoId == orden.Id))
                    return ServiceResult<PresupuestoOperacion>.Error("La orden ya posee un presupuesto.");
                var descripcion = await _context.Diagnosticos.Where(d => d.OrdenTrabajoId == orden.Id)
                    .Select(d => d.DescripcionActual).FirstOrDefaultAsync();
                if (string.IsNullOrWhiteSpace(descripcion))
                    return ServiceResult<PresupuestoOperacion>.Error("Debe registrar un diagnóstico con contenido.");
                var presupuesto = BorradorInicial(orden, orden.IngresoVehiculo.Turno);
                _context.Presupuestos.Add(presupuesto);
                _auditoria.RegistrarOperacion("PRESUPUESTO_CREADO", "OrdenTrabajo", orden.Id, usuarioSolicitanteId);
                return ServiceResult<PresupuestoOperacion>.Ok(new PresupuestoOperacion(orden.Id),
                    presupuesto.Items.Count == 0 ? "Presupuesto creado." : "Presupuesto creado con el servicio elegido en el turno.");
            });

        /// El cliente reservó conociendo el precio del servicio: el borrador parte de ese importe, no del vigente en el catálogo.
        public static Presupuesto BorradorInicial(OrdenTrabajo orden, Turno turno)
        {
            var presupuesto = new Presupuesto
            {
                OrdenTrabajoId = orden.Id, MecanicoId = orden.MecanicoId,
                Estado = EstadoPresupuesto.Borrador, FechaUltimaModificacion = DateTime.Now
            };
            if (turno is { ServicioNombre: { } nombre, ServicioPrecio: { } precio })
                presupuesto.Items.Add(new PresupuestoItem { Descripcion = nombre, Cantidad = 1, PrecioUnitario = precio });
            presupuesto.Total = presupuesto.CalcularTotal();
            return presupuesto;
        }

        /// Presupuesto ya aprobado de un servicio cuyo precio aceptó el cliente. Lo adicional sigue el circuito de ampliaciones.
        /// Devuelve null si no hay servicio o si falta la aceptación.
        public static Presupuesto? AprobadoPorAceptacion(OrdenTrabajo orden, Turno turno, int recibidoPorUsuarioId, bool aceptadoAlReservar)
        {
            if (turno.ServicioAceptadoEl is not { } aceptado) return null;
            var presupuesto = BorradorInicial(orden, turno);
            if (presupuesto.Items.Count == 0) return null;
            presupuesto.Estado = EstadoPresupuesto.Aprobado;
            presupuesto.Versiones.Add(new PresupuestoVersion
            {
                NumeroVersion = 1, Total = presupuesto.Total, Decision = EstadoPresupuestoVersion.Aprobado,
                FechaEnvio = aceptado, FechaDecision = aceptado, EnviadaPorUsuarioId = recibidoPorUsuarioId,
                // En el portal decide el propio cliente; en el mostrador lo registra quien recibe el vehículo.
                DecididaPorUsuarioId = aceptadoAlReservar ? turno.CreadoPorUsuarioId : recibidoPorUsuarioId,
                Items = presupuesto.Items.Select(i => new PresupuestoVersionItem
                { Descripcion = i.Descripcion, Cantidad = i.Cantidad, PrecioUnitario = i.PrecioUnitario }).ToList()
            });
            return presupuesto;
        }

        /// Ítem del servicio que el cliente aceptó: no puede quitarse ni abaratarse, sólo agregarse trabajo.
        public static bool EsServicioAceptado(Turno? turno, PresupuestoItem item) =>
            turno is { ServicioAceptadoEl: not null } && !item.RepuestoId.HasValue &&
            item.Descripcion == turno.ServicioNombre && item.PrecioUnitario == turno.ServicioPrecio;

        public async Task<ServiceResult<PresupuestoOperacion>> AgregarItemAsync(int presupuestoId, int usuarioSolicitanteId,
            string descripcion, int cantidad, decimal precioUnitario, int? repuestoId = null, int? garantiaItemId = null)
        {
            // Lo cubierto por la garantía no se cobra, cualquiera sea el precio enviado.
            if (garantiaItemId.HasValue) precioUnitario = 0m;
            if (string.IsNullOrWhiteSpace(descripcion) || cantidad <= 0 || precioUnitario < 0 ||
                precioUnitario > 9999999999999999.99m || decimal.Round(precioUnitario, 2) != precioUnitario)
                return ServiceResult<PresupuestoOperacion>.Error("Ingrese descripción, cantidad positiva y precio válido con hasta dos decimales.");
            return await EditarAsync(presupuestoId, usuarioSolicitanteId, async presupuesto =>
            {
                if (repuestoId.HasValue && !await _context.Repuestos.AnyAsync(r => r.Id == repuestoId.Value && r.Activo))
                    return ServiceResult.Error("Repuesto no encontrado o inactivo.");
                var concepto = descripcion.Trim();
                if (garantiaItemId.HasValue)
                {
                    var cobertura = await CoberturaAsync(presupuesto.OrdenTrabajoId);
                    if (cobertura == null || cobertura.Items.All(i => i.GarantiaItemId != garantiaItemId.Value))
                        return ServiceResult.Error("Ese ítem no está cubierto por la garantía con la que ingresó el vehículo.");
                    concepto = CoberturaGarantia.Concepto(concepto, cobertura.Id);
                }
                var subtotal = cantidad * precioUnitario;
                if (presupuesto.CalcularTotal() + subtotal > 9999999999999999.99m)
                    return ServiceResult.Error("El total excede el importe admitido.");
                presupuesto.Items.Add(new PresupuestoItem
                {
                    Descripcion = concepto, Cantidad = cantidad,
                    PrecioUnitario = precioUnitario, RepuestoId = repuestoId
                });
                return ServiceResult.Ok();
            });
        }

        /// Garantía con la que ingresó el vehículo y lo que cubre; null si es un trabajo común.
        public Task<GarantiaVigente?> CoberturaAsync(int ordenId) => new CoberturaGarantia(_context).DeLaOrdenAsync(ordenId);

        public Task<ServiceResult<PresupuestoOperacion>> EliminarItemAsync(int presupuestoId, int itemId, int usuarioSolicitanteId) =>
            EditarAsync(presupuestoId, usuarioSolicitanteId, presupuesto =>
            {
                var item = presupuesto.Items.SingleOrDefault(i => i.Id == itemId);
                if (item == null) return Task.FromResult(ServiceResult.Error("El ítem no pertenece al presupuesto."));
                presupuesto.Items.Remove(item);
                return Task.FromResult(ServiceResult.Ok());
            });

        private async Task<ServiceResult<PresupuestoOperacion>> EditarAsync(int presupuestoId, int usuarioId,
            Func<Presupuesto, Task<ServiceResult>> editar)
        {
            var ordenId = await OrdenIdAsync(presupuestoId);
            return await EjecutarAsync(ordenId, async orden =>
            {
                var usuario = await UsuarioAutorizadoAsync(usuarioId, "PRESUPUESTO_MODIFICAR");
                if (usuario == null || !await TecnicoAsync(orden, usuario)) return ErrorAcceso();
                if (!Editable(orden)) return ErrorEstado();
                var presupuesto = await PresupuestoEditableAsync(presupuestoId);
                if (presupuesto == null || !Enum.IsDefined(presupuesto.Estado)) return ErrorEstado();
                var totalAntes = presupuesto.Total;
                var itemsAntes = presupuesto.Items.Count;
                var turno = orden.IngresoVehiculo.Turno;
                var incluiaServicio = presupuesto.Items.Any(i => EsServicioAceptado(turno, i));
                var resultado = await editar(presupuesto);
                if (!resultado.Exitoso) return ServiceResult<PresupuestoOperacion>.Error(resultado.Mensaje);
                if (incluiaServicio && !presupuesto.Items.Any(i => EsServicioAceptado(turno, i)))
                    return ServiceResult<PresupuestoOperacion>.Error("El cliente ya aceptó este servicio y su precio: no puede quitarse. Agregue los trabajos adicionales como ítems nuevos.");
                presupuesto.Total = presupuesto.CalcularTotal();
                presupuesto.Estado = EstadoPresupuesto.Borrador;
                presupuesto.FechaUltimaModificacion = DateTime.Now;
                _auditoria.RegistrarOperacion("PRESUPUESTO_MODIFICADO", "Presupuesto", presupuesto.Id, usuarioId,
                    FormattableString.Invariant($"Ítems: {itemsAntes} -> {presupuesto.Items.Count}; total: {totalAntes:0.00} -> {presupuesto.Total:0.00}."));
                return ServiceResult<PresupuestoOperacion>.Ok(new PresupuestoOperacion(orden.Id), "Borrador actualizado. Debe enviarse para una nueva decisión.");
            });
        }

        public async Task<ServiceResult<PresupuestoOperacion>> EnviarAprobacionAsync(int presupuestoId,
            int usuarioSolicitanteId, IEnumerable<int>? evidenciaIds = null)
        {
            var ids = evidenciaIds?.ToList() ?? new List<int>();
            if (ids.Any(id => id <= 0) || ids.Count != ids.Distinct().Count())
                return ServiceResult<PresupuestoOperacion>.Error("Las evidencias deben tener identificadores positivos y no repetidos.");
            var ordenId = await OrdenIdAsync(presupuestoId);
            return await EjecutarAsync(ordenId, async orden =>
            {
                var usuario = await UsuarioAutorizadoAsync(usuarioSolicitanteId, "PRESUPUESTO_ENVIAR");
                if (usuario == null || !await TecnicoAsync(orden, usuario)) return ErrorAcceso();
                if (!Editable(orden)) return ErrorEstado();
                var presupuesto = await PresupuestoEditableAsync(presupuestoId);
                if (presupuesto == null || presupuesto.Estado != EstadoPresupuesto.Borrador)
                    return ServiceResult<PresupuestoOperacion>.Error("Sólo puede enviarse un presupuesto en borrador.");
                if (presupuesto.Items.Count == 0 || presupuesto.Items.Any(i =>
                    string.IsNullOrWhiteSpace(i.Descripcion) || i.Cantidad <= 0 || i.PrecioUnitario < 0))
                    return ServiceResult<PresupuestoOperacion>.Error("El presupuesto debe contener ítems válidos.");
                if (ids.Count > 0 && await _context.Evidencias.CountAsync(e =>
                    ids.Contains(e.Id) && e.OrdenTrabajoId == orden.Id) != ids.Count)
                    return ServiceResult<PresupuestoOperacion>.Error("Alguna evidencia no existe o pertenece a otra orden.");
                // Con la reparación iniciada sólo se admiten ampliaciones: se conserva todo lo previamente autorizado.
                if (orden.EstadoActual == EstadoOrden.EnReparacion)
                {
                    var aprobada = await _context.PresupuestoVersiones.AsNoTracking().Include(v => v.Items)
                        .Where(v => v.PresupuestoId == presupuesto.Id && v.Decision == EstadoPresupuestoVersion.Aprobado)
                        .OrderByDescending(v => v.NumeroVersion).FirstOrDefaultAsync();
                    if (aprobada != null && !ConservaAlcance(aprobada.Items.Select(i => new LineaAlcance(i.RepuestoId, i.Descripcion, i.Cantidad, i.PrecioUnitario)),
                            presupuesto.Items.Select(i => new LineaAlcance(i.RepuestoId, i.Descripcion, i.Cantidad, i.PrecioUnitario))))
                        return ServiceResult<PresupuestoOperacion>.Error("Con la reparación iniciada sólo pueden agregarse trabajos o materiales y ampliarse cantidades: no se pueden quitar ni reducir conceptos ya autorizados. Si debe reducirse el alcance, cancele la reparación declarando lo realizado y lo utilizado.");
                }
                var numero = (await _context.PresupuestoVersiones
                    .Where(v => v.PresupuestoId == presupuesto.Id)
                    .MaxAsync(v => (int?)v.NumeroVersion) ?? 0) + 1;
                var ahora = DateTime.Now;
                presupuesto.Total = presupuesto.CalcularTotal();
                if (presupuesto.Total < 0 || presupuesto.Total > 9999999999999999.99m)
                    return ServiceResult<PresupuestoOperacion>.Error("El total excede el importe admitido.");
                var version = new PresupuestoVersion
                {
                    PresupuestoId = presupuesto.Id, NumeroVersion = numero, Total = presupuesto.Total,
                    Decision = EstadoPresupuestoVersion.Pendiente, FechaEnvio = ahora,
                    EnviadaPorUsuarioId = usuario.Id,
                    Items = presupuesto.Items.OrderBy(i => i.Id).Select(i => new PresupuestoVersionItem
                    {
                        Descripcion = i.Descripcion, Cantidad = i.Cantidad,
                        PrecioUnitario = i.PrecioUnitario, RepuestoId = i.RepuestoId
                    }).ToList(),
                    Evidencias = ids.Select(id => new PresupuestoVersionEvidencia { EvidenciaTrabajoId = id }).ToList()
                };
                _context.PresupuestoVersiones.Add(version);
                presupuesto.Estado = EstadoPresupuesto.Pendiente;
                presupuesto.MotivoRechazo = null;
                presupuesto.FechaUltimaModificacion = ahora;
                // Ampliación: existe un alcance ya aprobado. La orden conserva su estado (los trabajos autorizados
                // continúan) y la nueva versión queda pendiente de decisión; sólo el presupuesto inicial detiene la orden.
                var esAmpliacion = await TieneVersionAprobadaAsync(presupuesto.Id);
                if (!esAmpliacion)
                    await CambiarEstadoAsync(orden, EstadoOrden.EsperandoAprobacion, usuario, true);
                await _notificaciones.ClienteAsync(orden.Id, esAmpliacion ? "Nueva ampliación de presupuesto disponible" : "Nuevo presupuesto disponible",
                    TipoRecursoNotificacion.PresupuestoPropio, orden.Id);
                _auditoria.RegistrarOperacion(esAmpliacion ? "PRESUPUESTO_AMPLIACION_ENVIADA" : "PRESUPUESTO_ENVIADO", "Presupuesto", presupuesto.Id, usuarioSolicitanteId,
                    $"Versión {numero}; orden #{orden.Id}.");
                return ServiceResult<PresupuestoOperacion>.Ok(new PresupuestoOperacion(orden.Id), esAmpliacion
                    ? "Ampliación enviada al cliente. Los trabajos ya aprobados pueden continuar; los adicionales requieren su aprobación."
                    : "Nueva versión enviada al cliente.");
            }, "El presupuesto está disponible para su aprobación.");
        }

        public readonly record struct LineaAlcance(int? RepuestoId, string Descripcion, int Cantidad, decimal PrecioUnitario);

        // Una versión conserva el alcance aprobado si, para cada concepto (repuesto o, si es trabajo, descripción),
        // cubre la cantidad aprobada y cada unidad aprobada queda cubierta por una unidad de precio no menor.
        // Las líneas se comparan unidad a unidad (precios descendentes): un mismo repuesto con precios distintos
        // no se reduce a un único precio mínimo o máximo.
        public static bool ConservaAlcance(IEnumerable<LineaAlcance> aprobadas, IEnumerable<LineaAlcance> nuevas)
        {
            static string Clave(LineaAlcance l) => l.RepuestoId.HasValue ? $"R{l.RepuestoId}" : "T" + l.Descripcion.Trim().ToUpperInvariant();
            static List<(long Cantidad, decimal Precio)> Tramos(IEnumerable<LineaAlcance> ls) =>
                ls.Where(l => l.Cantidad > 0).OrderByDescending(l => l.PrecioUnitario).Select(l => ((long)l.Cantidad, l.PrecioUnitario)).ToList();
            var porClave = nuevas.ToLookup(Clave);
            foreach (var grupo in aprobadas.GroupBy(Clave))
            {
                var requeridas = Tramos(grupo);
                var disponibles = Tramos(porClave[grupo.Key]);
                var j = 0;
                var resto = disponibles.Count > 0 ? disponibles[0].Cantidad : 0;
                foreach (var (cantidad, precio) in requeridas)
                {
                    var falta = cantidad;
                    while (falta > 0)
                    {
                        if (j >= disponibles.Count || disponibles[j].Precio < precio) return false;
                        var tomadas = Math.Min(falta, resto);
                        falta -= tomadas; resto -= tomadas;
                        if (resto == 0) { j++; resto = j < disponibles.Count ? disponibles[j].Cantidad : 0; }
                    }
                }
            }
            return true;
        }

        public Task<ServiceResult<PresupuestoOperacion>> AprobarAsync(int presupuestoVersionId, int usuarioSolicitanteId) =>
            DecidirAsync(presupuestoVersionId, usuarioSolicitanteId, true, null);

        public Task<ServiceResult<PresupuestoOperacion>> RechazarAsync(int presupuestoVersionId, int usuarioSolicitanteId, string motivo) =>
            DecidirAsync(presupuestoVersionId, usuarioSolicitanteId, false, motivo);

        private async Task<ServiceResult<PresupuestoOperacion>> DecidirAsync(int versionId, int usuarioId, bool aprobar, string? motivo)
        {
            var solicitante = await UsuarioAutorizadoAsync(usuarioId,
                aprobar ? "CLIENTE_PRESUPUESTO_APROBAR" : "CLIENTE_PRESUPUESTO_RECHAZAR");
            if (solicitante == null) return ErrorAcceso();
            if (!await ClienteDecisorAsync(solicitante, versionId))
                return ErrorAcceso();
            if (!aprobar && (string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length > 1000))
                return ServiceResult<PresupuestoOperacion>.Error("Indique un motivo de rechazo de hasta 1000 caracteres.");
            var ordenId = await _context.PresupuestoVersiones.Where(v => v.Id == versionId)
                .Select(v => (int?)v.Presupuesto.OrdenTrabajoId).FirstOrDefaultAsync();
            var ampliacionPrevia = await _context.PresupuestoVersiones.AnyAsync(v => v.Id == versionId &&
                v.Presupuesto.Versiones.Any(a => a.NumeroVersion < v.NumeroVersion && a.Decision == EstadoPresupuestoVersion.Aprobado));
            return await EjecutarAsync(ordenId, async orden =>
            {
                var usuario = await UsuarioAutorizadoAsync(usuarioId,
                    aprobar ? "CLIENTE_PRESUPUESTO_APROBAR" : "CLIENTE_PRESUPUESTO_RECHAZAR");
                if (usuario == null || !await ClienteDecisorAsync(usuario, versionId)) return ErrorAcceso();
                var version = await _context.PresupuestoVersiones
                    .Include(v => v.Items).Include(v => v.Presupuesto).FirstOrDefaultAsync(v => v.Id == versionId);
                var ampliacion = version != null && await _context.PresupuestoVersiones.AnyAsync(v =>
                    v.PresupuestoId == version.PresupuestoId && v.NumeroVersion < version.NumeroVersion &&
                    v.Decision == EstadoPresupuestoVersion.Aprobado);
                // Presupuesto inicial: orden en EsperandoAprobacion. Ampliación: la orden conserva Aprobado o EnReparacion
                // (EsperandoAprobacion se tolera por órdenes anteriores a esta regla).
                var estadoAdmite = orden.EstadoActual == EstadoOrden.EsperandoAprobacion || ampliacion && orden.Estado.AdmiteAmpliacion;
                if (version == null || !Editable(orden) || !estadoAdmite ||
                    version.Decision != EstadoPresupuestoVersion.Pendiente ||
                    version.Presupuesto.Estado != EstadoPresupuesto.Pendiente ||
                    await _context.PresupuestoVersiones.AnyAsync(v =>
                        v.PresupuestoId == version.PresupuestoId && v.NumeroVersion > version.NumeroVersion))
                    return ServiceResult<PresupuestoOperacion>.Error("La versión ya fue decidida o no está vigente para decisión.");
                var mensaje = aprobar ? (ampliacion ? "Ampliación aprobada." : "Versión aprobada.")
                    : ampliacion ? "Ampliación rechazada. Se conserva la última versión aprobada y continúan los trabajos autorizados."
                    : "Versión rechazada. La orden queda rechazada.";
                if (aprobar)
                {
                    if (version.Items.Count == 0) return ServiceResult<PresupuestoOperacion>.Error("La versión no contiene ítems.");
                    // Con la reparación iniciada el alcance ya autorizado no puede reducirse: se revalida al decidir,
                    // dentro de la transacción, porque la versión pudo enviarse antes de iniciarse la reparación.
                    if (ampliacion && orden.EstadoActual == EstadoOrden.EnReparacion)
                    {
                        var vigente = await _context.PresupuestoVersiones.AsNoTracking().Include(v => v.Items)
                            .Where(v => v.PresupuestoId == version.PresupuestoId && v.NumeroVersion < version.NumeroVersion &&
                                v.Decision == EstadoPresupuestoVersion.Aprobado)
                            .OrderByDescending(v => v.NumeroVersion).FirstAsync();
                        if (!ConservaAlcance(vigente.Items.Select(i => new LineaAlcance(i.RepuestoId, i.Descripcion, i.Cantidad, i.PrecioUnitario)),
                                version.Items.Select(i => new LineaAlcance(i.RepuestoId, i.Descripcion, i.Cantidad, i.PrecioUnitario))))
                            return ServiceResult<PresupuestoOperacion>.Error("Con la reparación iniciada la versión no puede reducir lo ya autorizado. Rechácela y, si debe reducirse el alcance, cancele la reparación mediante el cierre de la orden.");
                    }
                    var stock = await _stock.ProcesarAprobacionIncrementalAsync(orden.Id, usuario.Id, version.Id);
                    if (!stock.Exitoso) return ServiceResult<PresupuestoOperacion>.Error(stock.Mensaje);
                    if (!string.IsNullOrEmpty(stock.Mensaje)) mensaje += " " + stock.Mensaje;
                }
                var ahora = DateTime.Now;
                version.Decision = aprobar ? EstadoPresupuestoVersion.Aprobado : EstadoPresupuestoVersion.Rechazado;
                version.FechaDecision = ahora;
                version.DecididaPorUsuarioId = usuario.Id;
                version.MotivoRechazo = aprobar ? null : motivo!.Trim();
                // El rechazo de una ampliación no revoca el alcance aprobado: el presupuesto sigue Aprobado.
                version.Presupuesto.Estado = aprobar || ampliacion ? EstadoPresupuesto.Aprobado : EstadoPresupuesto.Rechazado;
                version.Presupuesto.MotivoRechazo = ampliacion ? null : version.MotivoRechazo;
                version.Presupuesto.FechaUltimaModificacion = ahora;
                if (!aprobar && ampliacion)
                    await RestaurarBorradorDesdeAprobadaAsync(version.Presupuesto);
                if (!ampliacion)
                    await CambiarEstadoAsync(orden, aprobar ? EstadoOrden.Aprobado : EstadoOrden.Rechazado, usuario, false);
                else if (orden.EstadoActual == EstadoOrden.EsperandoAprobacion)
                    await CambiarEstadoAsync(orden, EstadoOrden.Aprobado, usuario, false);
                var etiqueta = ampliacion ? "Ampliación de presupuesto " : "Presupuesto ";
                if (orden.MecanicoId.HasValue)
                    await _notificaciones.AgregarAsync(orden.MecanicoId.Value, etiqueta + (aprobar ? "aprobada" : "rechazada"),
                        $"Presupuesto versión #{version.Id} de orden #{orden.Id}: " + (aprobar ? "aprobado." : "rechazado."), TipoRecursoNotificacion.OrdenTrabajo, orden.Id);
                _auditoria.RegistrarOperacion(aprobar ? (ampliacion ? "PRESUPUESTO_AMPLIACION_APROBADA" : "PRESUPUESTO_APROBADO")
                        : (ampliacion ? "PRESUPUESTO_AMPLIACION_RECHAZADA" : "PRESUPUESTO_RECHAZADO"),
                    "PresupuestoVersion", version.Id, usuarioId, $"Orden #{orden.Id}; versión {version.NumeroVersion}.");
                return ServiceResult<PresupuestoOperacion>.Ok(new PresupuestoOperacion(orden.Id), mensaje);
            }, aprobar ? (ampliacionPrevia ? "La ampliación del presupuesto fue aprobada." : "El presupuesto fue aprobado.")
                : ampliacionPrevia ? "La ampliación del presupuesto fue rechazada. Continúan los trabajos ya aprobados."
                : "El presupuesto fue rechazado. Se detiene la reparación.");
        }

        private async Task<ServiceResult<PresupuestoOperacion>> EjecutarAsync(int? ordenId,
            Func<OrdenTrabajo, Task<ServiceResult<PresupuestoOperacion>>> accion, string? evento = null)
        {
            if (!ordenId.HasValue) return ServiceResult<PresupuestoOperacion>.Error("Orden o presupuesto no encontrado.");
            ServiceResult<PresupuestoOperacion> resultado;
            OrdenTrabajo? orden;
            await using (var tx = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable))
            {
                try
                {
                    // Todas las mutaciones del módulo bloquean primero la misma OT.
                    // UPDLOCK evita que dos lectores intenten convertir simultáneamente su bloqueo.
                    orden = await _context.OrdenesTrabajo.FromSqlInterpolated(
                        $"SELECT * FROM [OrdenesTrabajo] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {ordenId.Value}")
                        .FirstOrDefaultAsync();
                    if (orden == null) return ServiceResult<PresupuestoOperacion>.Error("Orden no encontrada.");
                    await _context.Entry(orden).ReloadAsync();
                    await _context.Entry(orden).Reference(o => o.Factura).LoadAsync();
                    await _context.Entry(orden).Reference(o => o.IngresoVehiculo).LoadAsync();
                    await _context.Entry(orden.IngresoVehiculo).Reference(i => i.Turno).LoadAsync();
                    resultado = await accion(orden);
                    if (!resultado.Exitoso)
                    {
                        await tx.RollbackAsync();
                        _context.ChangeTracker.Clear();
                        return resultado;
                    }
                    await _context.SaveChangesAsync();
                    await tx.CommitAsync();
                }
                catch (Exception ex) when (EsConflicto(ex))
                {
                    await tx.RollbackAsync();
                    _context.ChangeTracker.Clear();
                    return ServiceResult<PresupuestoOperacion>.Error("La operación coincidió con otro cambio. Actualice la pantalla y revise el estado antes de reintentar.");
                }
                catch
                {
                    await tx.RollbackAsync();
                    _context.ChangeTracker.Clear();
                    throw;
                }
            }
            if (evento != null)
            {
                try { await _observer.NotificarAsync(orden, evento); }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Operación confirmada en OT {OrdenId}; falló la notificación.", orden.Id);
                    resultado.Mensaje += " El cambio fue guardado, pero no pudo completarse la notificación.";
                }
            }
            return resultado;
        }

        private static bool EsConflicto(Exception ex) =>
            ex is SqlException sql && sql.Number is 1205 or 1222 or 2601 or 2627 ||
            ex.InnerException != null && EsConflicto(ex.InnerException);

        private Task<bool> TieneVersionAprobadaAsync(int presupuestoId) =>
            _context.PresupuestoVersiones.AnyAsync(v => v.PresupuestoId == presupuestoId && v.Decision == EstadoPresupuestoVersion.Aprobado);

        // Tras rechazar una ampliación, el borrador de trabajo vuelve al alcance vigente (última versión aprobada);
        // la versión rechazada y su motivo permanecen en el historial.
        private async Task RestaurarBorradorDesdeAprobadaAsync(Presupuesto presupuesto)
        {
            var vigente = await _context.PresupuestoVersiones.AsNoTracking().Include(v => v.Items)
                .Where(v => v.PresupuestoId == presupuesto.Id && v.Decision == EstadoPresupuestoVersion.Aprobado)
                .OrderByDescending(v => v.NumeroVersion).FirstAsync();
            await _context.Entry(presupuesto).Collection(p => p.Items).LoadAsync();
            _context.PresupuestoItems.RemoveRange(presupuesto.Items.ToList());
            presupuesto.Items = vigente.Items.Select(i => new PresupuestoItem
            {
                Descripcion = i.Descripcion, Cantidad = i.Cantidad, PrecioUnitario = i.PrecioUnitario, RepuestoId = i.RepuestoId
            }).ToList();
            presupuesto.Total = vigente.Total;
        }

        private Task<int?> OrdenIdAsync(int presupuestoId) => _context.Presupuestos
            .Where(p => p.Id == presupuestoId).Select(p => (int?)p.OrdenTrabajoId).FirstOrDefaultAsync();

        private Task<Presupuesto?> PresupuestoEditableAsync(int id) =>
            _context.Presupuestos.Include(p => p.Items).FirstOrDefaultAsync(p => p.Id == id);

        private Task<OrdenTrabajo?> OrdenConsultaAsync(int id) => _context.OrdenesTrabajo.AsNoTracking()
            .Include(o => o.IngresoVehiculo).ThenInclude(i => i.Turno).ThenInclude(t => t.Cliente)
            .Include(o => o.IngresoVehiculo!).ThenInclude(i => i.Vehiculo).ThenInclude(v => v!.Marca)
            .Include(o => o.IngresoVehiculo!).ThenInclude(i => i.Vehiculo).ThenInclude(v => v!.Modelo)
            .Include(o => o.Factura).FirstOrDefaultAsync(o => o.Id == id);

        private async Task<Usuario?> UsuarioAutorizadoAsync(int id, string patente)
        {
            if (!await _permisos.TienePermisoAsync(id, patente)) return null;
            return await _context.Usuarios.AsNoTracking().Include(u => u.Persona)
                .FirstOrDefaultAsync(u => u.Id == id && u.Activo && u.Persona.Activo);
        }

        private async Task<bool> TecnicoAsync(OrdenTrabajo orden, Usuario usuario) =>
            await _permisos.EsAdministradorAsync(usuario.Id) ||
            orden.MecanicoId == usuario.PersonaId && await _context.PersonaRoles.AnyAsync(pr =>
                pr.PersonaId == usuario.PersonaId && pr.Persona.Activo && pr.FechaBaja == null &&
                pr.Rol.Activo && pr.Rol.Nombre == RolesSistema.MECANICO);

        // Exclusivo de decisiones; las consultas conservan su autorización administrativa.
        private static IQueryable<Usuario> ClientesParaDecision(IQueryable<Usuario> usuarios, int clienteId) =>
            usuarios.Where(u => u.PersonaId == clienteId && u.Activo && u.Persona.Activo &&
                u.Persona.Roles.Any(r => r.FechaBaja == null && r.Rol.Activo && r.Rol.Nombre == RolesSistema.CLIENTE) &&
                !u.Persona.Roles.Any(r => r.FechaBaja == null && r.Rol.Activo && r.Rol.Nombre != RolesSistema.CLIENTE));

        // Disponibilidad de presentación; los POST siguen revalidando bajo transacción.
        public async Task<bool> PuedeDecidirAsync(int versionId, int usuarioId)
        {
            var usuario = await UsuarioAutorizadoAsync(usuarioId, "CLIENTE_PRESUPUESTO_VER");
            return usuario != null && await ClienteDecisorAsync(usuario, versionId) &&
                await _permisos.TieneAlgunoAsync(usuarioId,
                    "CLIENTE_PRESUPUESTO_APROBAR", "CLIENTE_PRESUPUESTO_RECHAZAR");
        }

        private async Task<bool> ClienteDecisorAsync(Usuario usuario, int versionId)
        {
            var clienteId = await _context.PresupuestoVersiones.AsNoTracking().Where(v => v.Id == versionId)
                .Select(v => (int?)v.Presupuesto.OrdenTrabajo.IngresoVehiculo.Turno.ClienteId).FirstOrDefaultAsync();
            return clienteId.HasValue &&
                await ClientesParaDecision(_context.Usuarios.AsNoTracking(), clienteId.Value).AnyAsync(u => u.Id == usuario.Id) &&
                await new ClienteHabilitadoService(_context).EstaHabilitadoAsync(usuario.PersonaId);
        }

        private async Task<bool> PropietarioAsync(OrdenTrabajo orden, Usuario usuario) =>
            await _permisos.EsAdministradorAsync(usuario.Id) ||
            orden.IngresoVehiculo.Turno.ClienteId == usuario.PersonaId;

        private static bool Editable(OrdenTrabajo orden) =>
            !orden.FechaFin.HasValue && orden.Factura == null &&
            orden.Estado.AdmiteTrabajoTecnico;

        private async Task CambiarEstadoAsync(OrdenTrabajo orden, EstadoOrden destino, Usuario usuario, bool tecnico)
        {
            var anterior = orden.EstadoActual;
            _estados.CambiarEstado(orden, destino);
            orden.HistorialEstados.Last().MecanicoId =
                tecnico && !await _permisos.EsAdministradorAsync(usuario.Id) ? usuario.PersonaId : null;
            if (anterior != orden.EstadoActual)
                _auditoria.RegistrarOperacion("CAMBIO_ESTADO_ORDEN", "OrdenTrabajo", orden.Id, usuario.Id,
                    $"Estado: {anterior} -> {orden.EstadoActual}.");
        }

        private static ServiceResult<PresupuestoOperacion> ErrorAcceso() => ServiceResult<PresupuestoOperacion>.Error("No tiene permisos sobre este presupuesto.");
        private static ServiceResult<PresupuestoOperacion> ErrorEstado() => ServiceResult<PresupuestoOperacion>.Error("La orden no admite esta operación: revise estado, cierre y factura.");
    }
}
