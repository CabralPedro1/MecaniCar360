using System.Security.Cryptography;
using System.Text;
using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Models.DTOs;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services
{
    public enum AccionPermiso { Heredar = 0, Permitir = 1, Denegar = 2 }

    public sealed record CambioPermiso(string Patente, AccionPermiso Accion);

    public sealed record ItemVistaPrevia(string Patente, string Antes, string Despues, bool EfectivoAntes, bool EfectivoDespues,
        string? Error, IReadOnlyList<string> Advertencias, bool SinCambio);

    public sealed record VistaPreviaPermisos(IReadOnlyList<ItemVistaPrevia> Items, bool HayErrores, bool HayCambios, bool ReduceAcceso);

    public sealed record EstadoPermisosPersona(PermisoService.DetallePermisosPersona Detalle, string Huella,
        IReadOnlyList<string> Motivos, string Nombre = "");

    /// <summary>
    /// Administración de excepciones individuales (PersonaPatente) sobre la herencia por rol/familia. Toda regla de
    /// elegibilidad procede de <see cref="PoliticaPermisosIndividuales"/> (misma fuente que el resolutor); el servidor
    /// revalida dentro de la transacción y la interfaz sólo presenta. Orden de bloqueos: protección global de
    /// integridad (interceptor) → mutex ADMIN (M1) → fila de la Persona objetivo.
    /// </summary>
    public class PermisosIndividualesService
    {
        private readonly MecaniCarContext _context;
        private readonly PermisoService _permisos;
        private readonly AuditoriaService _auditoria;

        public PermisosIndividualesService(MecaniCarContext context, PermisoService permisos, AuditoriaService auditoria)
        {
            _context = context; _permisos = permisos; _auditoria = auditoria;
        }

        private async Task<bool> ActorAutorizadoAsync(int actorId) =>
            await _permisos.EsAdministradorAsync(actorId) &&
            await _permisos.TienePermisoAsync(actorId, PoliticaPermisosIndividuales.PatenteAdministracion);

        private static string Nombre(AccionPermiso a) => a.ToString();

        private static string? ValidarObjetivo(PermisoService.DetallePermisosPersona? d)
        {
            if (d == null) return "Persona no encontrada.";
            if (!d.PersonaActiva) return "La persona está desactivada: no admite permisos individuales.";
            if (d.CombinacionIncompatible) return "La persona posee una combinación de roles incompatible (CLIENTE con roles internos): no se le otorgan permisos y debe regularizarse antes de administrar excepciones.";
            if (d.EsAdmin) return "Un administrador no admite excepciones individuales.";
            if (d.SoloCliente) return "Un cliente no admite permisos individuales.";
            if (d.RolesOperativos.Count == 0) return "La persona no posee ningún rol interno operativo vigente.";
            return null;
        }

        private static string Huella(PermisoService.DetallePermisosPersona d)
        {
            var sb = new StringBuilder();
            foreach (var r in d.Roles.OrderBy(r => r.Id)) sb.Append("R").Append(r.Id).Append(';');
            foreach (var e in d.Excepciones.OrderBy(e => e.Patente, StringComparer.Ordinal))
                sb.Append(e.Patente).Append(':').Append((byte)e.Efecto).Append(':').Append(e.FechaUtc.Ticks).Append(':').Append(e.Motivo).Append(';');
            sb.Append(d.PersonaActiva ? 'A' : 'I');
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
        }

        private static AccionPermiso Actual(PermisoService.DetallePermisosPersona d, string patente)
        {
            var e = d.Excepciones.FirstOrDefault(x => x.Patente.Equals(patente, StringComparison.OrdinalIgnoreCase));
            return e == null ? AccionPermiso.Heredar : e.Efecto == EfectoPatente.Permitir ? AccionPermiso.Permitir : AccionPermiso.Denegar;
        }

        /// <summary>Lectura para la pantalla: detalle resuelto + huella de concurrencia.</summary>
        public async Task<ServiceResult<EstadoPermisosPersona>> ObtenerAsync(int actorId, int personaId)
        {
            if (!await ActorAutorizadoAsync(actorId)) return ServiceResult<EstadoPermisosPersona>.Error("Acceso denegado.");
            var d = await _permisos.ResolverDetalleAsync(personaId);
            if (d == null) return ServiceResult<EstadoPermisosPersona>.Error("Persona no encontrada.");
            var persona = await _context.Personas.AsNoTracking().Where(p => p.Id == personaId)
                .Select(p => new { p.Nombre, p.Apellido }).FirstAsync();
            return ServiceResult<EstadoPermisosPersona>.Ok(new(d, Huella(d), Array.Empty<string>(), $"{persona.Nombre} {persona.Apellido}".Trim()));
        }

        /// <summary>Evalúa un lote sin escribir nada. Se reutiliza dentro de la transacción de aplicación.</summary>
        public static VistaPreviaPermisos Evaluar(PermisoService.DetallePermisosPersona d, IReadOnlyList<CambioPermiso> cambios)
        {
            var heredadas = new HashSet<string>(d.Heredadas.Keys, StringComparer.OrdinalIgnoreCase);
            var objetivo = new Dictionary<string, AccionPermiso>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in d.Excepciones)
                objetivo[e.Patente] = e.Efecto == EfectoPatente.Permitir ? AccionPermiso.Permitir : AccionPermiso.Denegar;

            var errores = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in cambios)
            {
                if (!vistos.Add(c.Patente)) { errores[c.Patente] = "Permiso específico repetido en el lote."; continue; }
                var actual = Actual(d, c.Patente);
                if (c.Accion == actual) continue;   // sin cambio real
                string? error = c.Accion switch
                {
                    AccionPermiso.Permitir => PoliticaPermisosIndividuales.MotivoNoConcedible(c.Patente, d.RolesOperativos, heredadas),
                    AccionPermiso.Denegar => PoliticaPermisosIndividuales.MotivoNoDenegable(c.Patente, heredadas),
                    _ => null
                };
                if (error != null) errores[c.Patente] = error; else objetivo[c.Patente] = c.Accion;
                if (error == null && c.Accion == AccionPermiso.Heredar) objetivo.Remove(c.Patente);
            }
            foreach (var c in cambios.Where(c => c.Accion == AccionPermiso.Heredar && !errores.ContainsKey(c.Patente)))
                objetivo.Remove(c.Patente);

            bool Efectivo(IReadOnlyDictionary<string, AccionPermiso> estado, string p)
            {
                estado.TryGetValue(p, out var a);
                if (a == AccionPermiso.Denegar) return false;
                // Mismo criterio que PermisoService: una concesión que ya no es admisible no otorga acceso.
                return heredadas.Contains(p) || a == AccionPermiso.Permitir &&
                    PoliticaPermisosIndividuales.MotivoNoConcedible(p, d.RolesOperativos, heredadas) == null;
            }
            var previo = d.Excepciones.ToDictionary(e => e.Patente,
                e => e.Efecto == EfectoPatente.Permitir ? AccionPermiso.Permitir : AccionPermiso.Denegar, StringComparer.OrdinalIgnoreCase);

            var items = new List<ItemVistaPrevia>();
            // Los avisos dependen de la configuración que quedará tras el lote, incluso si la cuenta está inactiva.
            var configuradas = PoliticaPermisosIndividuales.Clasificadas.Where(p => Efectivo(objetivo, p)).ToArray();
            var cuentaHabilitada = d.PersonaActiva && d.CuentaActiva && d.UsuarioId.HasValue;
            var reduce = false;
            foreach (var c in cambios.GroupBy(c => c.Patente, StringComparer.OrdinalIgnoreCase).Select(g => g.First()))
            {
                var antes = Actual(d, c.Patente);
                var despues = errores.ContainsKey(c.Patente) ? antes : (objetivo.TryGetValue(c.Patente, out var o) ? o : AccionPermiso.Heredar);
                var efAntes = Efectivo(previo, c.Patente);
                var efDespues = Efectivo(objetivo, c.Patente);
                if (efAntes && !efDespues) reduce = true;
                var avisos = new List<string>();
                var clase = PoliticaPermisosIndividuales.Clase(c.Patente);
                if (clase != null && !errores.ContainsKey(c.Patente) && despues != antes)
                {
                    if (efDespues)
                        foreach (var req in clase.Requiere.Where(r => !Efectivo(objetivo, r)))
                            avisos.Add($"Requiere además {req}, que no estaría disponible.");
                    if (!efDespues)
                        foreach (var otra in configuradas.Where(p => PoliticaPermisosIndividuales.Clase(p)?.Requiere
                            .Contains(c.Patente, StringComparer.OrdinalIgnoreCase) == true).OrderBy(p => p, StringComparer.Ordinal))
                            avisos.Add($"{MecaniCar360.Helpers.NombresPermisos.Nombre(otra)} ({otra}) depende de este permiso específico y quedaría sin efecto.");
                }
                // La reducción de la configuración sigue revocando sesiones incluso con la cuenta inactiva.
                items.Add(new ItemVistaPrevia(c.Patente, Nombre(antes), Nombre(despues), cuentaHabilitada && efAntes, cuentaHabilitada && efDespues,
                    errores.TryGetValue(c.Patente, out var er) ? er : null, avisos, antes == despues));
            }
            return new VistaPreviaPermisos(items, errores.Count > 0, items.Any(i => !i.SinCambio && i.Error == null), reduce);
        }

        public async Task<ServiceResult<VistaPreviaPermisos>> PrevisualizarAsync(int actorId, int personaId, IReadOnlyList<CambioPermiso> cambios)
        {
            if (!await ActorAutorizadoAsync(actorId)) return ServiceResult<VistaPreviaPermisos>.Error("Acceso denegado.");
            if (await EsAutoEdicionAsync(actorId, personaId)) return ServiceResult<VistaPreviaPermisos>.Error("No puede modificar sus propios permisos.");
            if (cambios.Count == 0 || cambios.Count > PoliticaPermisosIndividuales.MaximoCambiosPorLote)
                return ServiceResult<VistaPreviaPermisos>.Error($"Indique entre 1 y {PoliticaPermisosIndividuales.MaximoCambiosPorLote} cambios.");
            var d = await _permisos.ResolverDetalleAsync(personaId);
            var rechazo = ValidarObjetivo(d);
            if (rechazo != null) return ServiceResult<VistaPreviaPermisos>.Error(rechazo);
            return ServiceResult<VistaPreviaPermisos>.Ok(Evaluar(d!, cambios));
        }

        private Task<bool> EsAutoEdicionAsync(int actorId, int personaId) =>
            _context.Usuarios.AsNoTracking().AnyAsync(u => u.Id == actorId && u.PersonaId == personaId);

        public Task<ServiceResult> RestablecerTodoAsync(int actorId, int personaId, string? motivo, string huella) =>
            AplicarInternoAsync(actorId, personaId, null, motivo, huella);

        public Task<ServiceResult> AplicarAsync(int actorId, int personaId, IReadOnlyList<CambioPermiso> cambios, string? motivo, string huella) =>
            AplicarInternoAsync(actorId, personaId, cambios, motivo, huella);

        private async Task<ServiceResult> AplicarInternoAsync(int actorId, int personaId, IReadOnlyList<CambioPermiso>? cambios,
            string? motivoCrudo, string huella)
        {
            if (!await ActorAutorizadoAsync(actorId)) return ServiceResult.Error("Acceso denegado.");
            var errorMotivo = PoliticaPermisosIndividuales.ValidarMotivo(motivoCrudo, out var motivo);
            if (errorMotivo != null) return ServiceResult.Error(errorMotivo);
            if (cambios != null && (cambios.Count == 0 || cambios.Count > PoliticaPermisosIndividuales.MaximoCambiosPorLote))
                return ServiceResult.Error($"Indique entre 1 y {PoliticaPermisosIndividuales.MaximoCambiosPorLote} cambios.");
            if (_context.Database.CurrentTransaction != null || _context.ChangeTracker.HasChanges())
                return ServiceResult.Error("No se pueden modificar permisos con otra operación pendiente.");

            string? rechazo = null;
            var confirmado = false;
            await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            try
            {
                await _permisos.BloquearAdministradoresAsync();
                var persona = await _context.Personas.FromSqlInterpolated(
                    $"SELECT * FROM [Personas] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {personaId}").AsNoTracking().SingleOrDefaultAsync();
                if (persona == null) return ServiceResult.Error("Persona no encontrada.");
                if (!await ActorAutorizadoAsync(actorId)) return ServiceResult.Error("Acceso denegado.");
                if (await EsAutoEdicionAsync(actorId, personaId)) { rechazo = "Intento de autoedición."; return ServiceResult.Error("No puede modificar sus propios permisos."); }

                var d = await _permisos.ResolverDetalleAsync(personaId);
                var objetivoError = ValidarObjetivo(d);
                if (objetivoError != null) { rechazo = objetivoError; return ServiceResult.Error(objetivoError); }
                if (!string.Equals(Huella(d!), huella, StringComparison.Ordinal))
                { rechazo = "Configuración modificada por otra operación."; return ServiceResult.Error("Los permisos o roles de la persona cambiaron mientras revisaba. Recargue la pantalla y repita."); }

                var lote = cambios ?? d!.Excepciones.Select(e => new CambioPermiso(e.Patente, AccionPermiso.Heredar)).ToList();
                if (lote.Count == 0) return ServiceResult.Ok("La persona no tiene excepciones individuales: ya hereda todo de sus roles.");
                var vista = Evaluar(d!, lote);
                if (vista.HayErrores)
                { rechazo = string.Join(" | ", vista.Items.Where(i => i.Error != null).Select(i => $"{i.Patente}: {i.Error}")); return ServiceResult.Error("Hay cambios no admitidos; revise la vista previa."); }
                if (!vista.HayCambios) return ServiceResult.Ok("No hay cambios que aplicar.");

                var existentes = await _context.PersonaPatentes.Include(x => x.Patente).Where(x => x.PersonaId == personaId).ToListAsync();
                var patentes = await _context.Patentes.Where(p => p.Activo && vista.Items.Select(i => i.Patente).Contains(p.Nombre)).ToListAsync();
                var ahora = DateTime.UtcNow;
                foreach (var item in vista.Items.Where(i => !i.SinCambio))
                {
                    var patente = patentes.SingleOrDefault(p => p.Nombre.Equals(item.Patente, StringComparison.OrdinalIgnoreCase));
                    if (patente == null) { rechazo = "Patente inexistente o inactiva: " + item.Patente; return ServiceResult.Error("Patente inexistente o inactiva."); }
                    var fila = existentes.SingleOrDefault(x => x.PatenteId == patente.Id);
                    var despues = Enum.Parse<AccionPermiso>(item.Despues);
                    if (despues == AccionPermiso.Heredar)
                    {
                        if (fila != null) _context.PersonaPatentes.Remove(fila);
                    }
                    else
                    {
                        var efecto = despues == AccionPermiso.Permitir ? EfectoPatente.Permitir : EfectoPatente.Denegar;
                        if (fila == null)
                            _context.PersonaPatentes.Add(new PersonaPatente { PersonaId = personaId, PatenteId = patente.Id, Efecto = efecto,
                                Motivo = motivo, FechaUtc = ahora, OtorgadoPorUsuarioId = actorId });
                        else { fila.Efecto = efecto; fila.Motivo = motivo; fila.FechaUtc = ahora; fila.OtorgadoPorUsuarioId = actorId; }
                    }
                    var accion = despues switch
                    {
                        AccionPermiso.Permitir => "PERMISO_INDIVIDUAL_CONCEDIDO",
                        AccionPermiso.Denegar => "PERMISO_INDIVIDUAL_DENEGADO",
                        _ => "PERMISO_INDIVIDUAL_RESTABLECIDO"
                    };
                    _auditoria.RegistrarOperacion(accion, "Persona", personaId, actorId,
                        $"Patente {item.Patente}; configuración {item.Antes} → {item.Despues}; efectivo {(item.EfectivoAntes ? "sí" : "no")} → {(item.EfectivoDespues ? "sí" : "no")}; motivo: {motivo}");
                }
                if (vista.ReduceAcceso && d!.UsuarioId is int cuentaId)
                {
                    var cuenta = await _context.Usuarios.SingleOrDefaultAsync(u => u.Id == cuentaId);
                    if (cuenta != null)
                    {
                        cuenta.SecurityStamp = Guid.NewGuid().ToString("N");
                        _auditoria.RegistrarOperacion("SESIONES_REVOCADAS_POR_PERMISOS", "Persona", personaId, actorId,
                            "Reducción efectiva de permisos: se cierran las sesiones abiertas de la cuenta.");
                    }
                }
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                confirmado = true;
                return ServiceResult.Ok("Permisos individuales actualizados.");
            }
            catch (DbUpdateException)
            {
                rechazo = "Error de persistencia.";
                return ServiceResult.Error("No se pudo guardar el cambio. Recargue e intente nuevamente.");
            }
            finally
            {
                if (!confirmado)
                {
                    try { await transaction.RollbackAsync(); } catch (InvalidOperationException) { }
                    _context.ChangeTracker.Clear();
                    if (rechazo != null)
                    {
                        try
                        {
                            _auditoria.RegistrarOperacion("PERMISO_INDIVIDUAL_RECHAZADO", "Persona", personaId, actorId,
                                rechazo.Length > 1800 ? rechazo[..1800] : rechazo);
                            await _context.SaveChangesAsync();
                        }
                        catch (Exception) { _context.ChangeTracker.Clear(); }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Limpieza coherente de excepciones cuando cambia la situación de la persona. Se invoca DENTRO de la
    /// transacción de quien cambia el rol/estado, antes de su SaveChanges. Nunca reactiva nada.
    /// </summary>
    internal static class DepuradorExcepciones
    {
        internal enum Modo { ConcesionesIncompatibles, TodasLasExcepciones, TodasLasConcesiones }

        internal static async Task<int> DepurarAsync(MecaniCarContext context, AuditoriaService auditoria, int personaId, int actorId,
            Modo modo, IReadOnlyCollection<string> rolesOperativosRestantes, string motivoSistema)
        {
            var filas = await context.PersonaPatentes.Include(x => x.Patente).Where(x => x.PersonaId == personaId).ToListAsync();
            var vacio = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var quitar = modo switch
            {
                Modo.TodasLasExcepciones => filas,
                Modo.TodasLasConcesiones => filas.Where(x => x.Efecto == EfectoPatente.Permitir).ToList(),
                _ => filas.Where(x => x.Efecto == EfectoPatente.Permitir &&
                    PoliticaPermisosIndividuales.MotivoNoConcedible(x.Patente.Nombre, rolesOperativosRestantes, vacio) != null).ToList()
            };
            foreach (var f in quitar)
            {
                context.PersonaPatentes.Remove(f);
                auditoria.RegistrarOperacion(f.Efecto == EfectoPatente.Permitir ? "PERMISO_INDIVIDUAL_REVOCADO" : "PERMISO_INDIVIDUAL_ELIMINADO",
                    "Persona", personaId, actorId, $"Patente {f.Patente.Nombre}; {f.Efecto}; {motivoSistema}");
            }
            return quitar.Count;
        }
    }
}
