using MecaniCar360.Data;
using MecaniCar360.Models;
using MecaniCar360.Patterns.Composite;
using Microsoft.EntityFrameworkCore;

namespace MecaniCar360.Services
{
    public class PermisoService
    {
        private readonly MecaniCarContext _context;

        // Resolución memoizada SOLO durante la vida de esta instancia (una petición HTTP: servicio Scoped).
        // No hay caché entre peticiones: una revocación se ve en la petición siguiente. Dentro de la petición
        // se descarta ante cualquier guardado o fallo de guardado del contexto y no se usa dentro de una
        // transacción, de modo que las revalidaciones transaccionales siempre leen el estado actual.
        private sealed record PerfilPermisos(bool EsAdmin, HashSet<string> Patentes);
        private sealed record CatalogoPermisos(
            Dictionary<int, Familia> Familias,
            Dictionary<int, List<Patente>> PatentesPorFamilia);

        private readonly Dictionary<int, PerfilPermisos> _perfiles = new();
        private CatalogoPermisos? _catalogo;

        public PermisoService(
            MecaniCarContext context)
        {
            _context = context;
            _context.SavedChanges += (_, _) => Invalidar();
            _context.SaveChangesFailed += (_, _) => Invalidar();
        }

        internal void Invalidar()
        {
            _perfiles.Clear();
            _catalogo = null;
        }

        private bool PuedeMemorizar => _context.Database.CurrentTransaction == null;

        // =====================================
        // VERIFICAR PERMISO
        // =====================================

        public async Task<bool> TieneAlgunoAsync(int usuarioId, params string[] patentes)
        {
            var perfil = await ObtenerPerfilAsync(usuarioId);
            return perfil.EsAdmin || patentes.Any(perfil.Patentes.Contains);
        }

        public Task<int?> ObtenerPersonaActivaIdAsync(int usuarioId) =>
            _context.Usuarios.AsNoTracking()
                .Where(u => u.Id == usuarioId && u.Activo && u.Persona.Activo)
                .Select(u => (int?)u.PersonaId).FirstOrDefaultAsync();

        public async Task<bool> EsAdministradorAsync(int usuarioId)
        {
            return (await ObtenerPerfilAsync(usuarioId)).EsAdmin;
        }

        public Task<bool> EsCajaAsync(int usuarioId) => _context.Usuarios.AsNoTracking()
            .AnyAsync(u => u.Id == usuarioId && u.Activo && u.Persona.Activo &&
                u.Persona.Roles.Any(r => r.FechaBaja == null && r.Rol.Activo && r.Rol.Nombre == RolesSistema.CAJA));

        internal async Task BloquearAdministradoresAsync()
        {
            if (_context.Database.CurrentTransaction == null)
                throw new InvalidOperationException("La proteccion ADMIN requiere una transaccion activa.");

            var rol = await _context.Roles.FromSqlInterpolated(
                $"SELECT * FROM [Roles] WITH (UPDLOCK, HOLDLOCK) WHERE [Nombre] = {RolesSistema.ADMIN}")
                .AsNoTracking().SingleOrDefaultAsync();
            if (rol == null)
                throw new InvalidOperationException("No existe el rol ADMIN requerido para proteger administradores.");

            // Refrescar el grafo de seguridad consultado antes de esperar el mutex.
            // No descartar escrituras pendientes del caller ni limpiar el ChangeTracker.
            var entradas = _context.ChangeTracker.Entries().Where(e =>
                e.Entity is Usuario or Persona or PersonaRol or Rol or
                    Familia or RolFamilia or FamiliaPatente or Patente).ToList();
            if (entradas.Any(e => e.State != EntityState.Unchanged))
                throw new InvalidOperationException("La proteccion ADMIN requiere entidades de seguridad sin cambios pendientes.");
            foreach (var entrada in entradas)
                await entrada.ReloadAsync();
            Invalidar();
        }

        public async Task<bool> EsAdministradorEfectivoPersonaAsync(
            int personaId)
        {
            return await _context.PersonaRoles
                .AnyAsync(pr =>
                    pr.PersonaId == personaId &&
                    pr.FechaBaja == null &&
                    pr.Rol.Activo &&
                    pr.Rol.Nombre == RolesSistema.ADMIN &&
                    pr.Persona.Activo &&
                    pr.Persona.Usuario != null &&
                    pr.Persona.Usuario.Activo);
        }

        public Task<int> ContarAdministradoresEfectivosAsync()
        {
            return _context.PersonaRoles
                .CountAsync(pr =>
                    pr.FechaBaja == null &&
                    pr.Rol.Activo &&
                    pr.Rol.Nombre == RolesSistema.ADMIN &&
                    pr.Persona.Activo &&
                    pr.Persona.Usuario != null &&
                    pr.Persona.Usuario.Activo);
        }

        public async Task<bool>
            TienePermisoAsync(
                int usuarioId,
                string patente)
        {
            var perfil = await ObtenerPerfilAsync(usuarioId);
            // ADMIN: bypass vigente (rol ADMIN activo y vigente); el resto, por patentes efectivas.
            return perfil.EsAdmin || perfil.Patentes.Contains(patente);
        }


        // =====================================
        // OBTENER PERMISOS
        // =====================================

        public async Task<List<string>>
            ObtenerPatentesAsync(
                int usuarioId)
        {
            var perfil = await ObtenerPerfilAsync(usuarioId);
            if (perfil.EsAdmin)
            {
                return await _context.Patentes
                    .Where(p => p.Activo)
                    .Select(p => p.Nombre)
                    .ToListAsync();
            }
            return perfil.Patentes.ToList();
        }

        private async Task<bool> ClientePendienteAsync(Usuario usuario) =>
            usuario.Persona.Roles.Any(r => r.FechaBaja == null && r.Rol.Nombre == RolesSistema.CLIENTE)
            && !usuario.Persona.Roles.Any(r => r.FechaBaja == null && r.Rol.Nombre != RolesSistema.CLIENTE)
            && !await new ClienteHabilitadoService(_context).EstaHabilitadoAsync(usuario.PersonaId);

        public async Task<PermisosVisuales> ResolverParaVistaAsync(int usuarioId)
        {
            var perfil = await ObtenerPerfilAsync(usuarioId);
            return perfil.EsAdmin
                ? new(true, Array.Empty<string>())
                : new(false, perfil.Patentes.ToArray());
        }

        private async Task<PerfilPermisos> ObtenerPerfilAsync(int usuarioId)
        {
            var memorizar = PuedeMemorizar;
            if (memorizar && _perfiles.TryGetValue(usuarioId, out var previo)) return previo;

            var usuario = await ObtenerUsuarioConPermisosAsync(usuarioId);
            PerfilPermisos perfil;
            if (usuario == null || await ClientePendienteAsync(usuario))
                perfil = new(false, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            else if (EsAdministrador(usuario))
                perfil = new(true, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            else
            {
                var componentes = await ConstruirComponentesAsync(usuario, memorizar);
                perfil = new(false, new HashSet<string>(
                    RecorridoPermisos.ObtenerPatentes(componentes), StringComparer.OrdinalIgnoreCase));
            }
            if (memorizar) _perfiles[usuarioId] = perfil;
            return perfil;
        }

        // Árbol activo de familias y sus patentes: dos consultas agrupadas sin seguimiento (no una por familia).
        private async Task<CatalogoPermisos> CargarCatalogoAsync(bool memorizar)
        {
            if (memorizar && _catalogo != null) return _catalogo;
            var familias = await _context.Familias.AsNoTracking()
                .Where(f => f.Activo).ToDictionaryAsync(f => f.Id);
            var relaciones = await _context.FamiliaPatentes.AsNoTracking()
                .Where(fp => fp.Familia.Activo)
                .Select(fp => new { fp.FamiliaId, fp.Patente }).ToListAsync();
            var porFamilia = relaciones.GroupBy(r => r.FamiliaId)
                .ToDictionary(g => g.Key, g => g.Select(r => r.Patente).ToList());
            var catalogo = new CatalogoPermisos(familias, porFamilia);
            if (memorizar) _catalogo = catalogo;
            return catalogo;
        }

        private async Task<IReadOnlyList<IComponentePermiso>> ConstruirComponentesAsync(Usuario usuario, bool memorizar)
        {
            var raices = usuario.Persona.Roles
                .Where(pr => pr.FechaBaja == null && pr.Rol.Activo)
                .SelectMany(pr => pr.Rol.Familias)
                .Select(rf => rf.FamiliaId).Distinct().ToList();
            return await ConstruirDesdeRaicesAsync(raices, memorizar);
        }

        // Consulta de sólo lectura: patentes efectivas de uno o más roles (familias del rol y sus hijas activas).
        public async Task<List<string>> ObtenerPatentesDeRolesAsync(IEnumerable<int> rolIds)
        {
            var ids = rolIds.ToList();
            var raices = await _context.RolFamilias.AsNoTracking()
                .Where(rf => ids.Contains(rf.RolId) && rf.Rol.Activo).Select(rf => rf.FamiliaId).Distinct().ToListAsync();
            var componentes = await ConstruirDesdeRaicesAsync(raices, PuedeMemorizar);
            return RecorridoPermisos.ObtenerPatentes(componentes).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private async Task<IReadOnlyList<IComponentePermiso>> ConstruirDesdeRaicesAsync(List<int> raices, bool memorizar)
        {
            if (raices.Count == 0) return Array.Empty<IComponentePermiso>();

            var catalogo = await CargarCatalogoAsync(memorizar);
            var hijasPorPadre = catalogo.Familias.Values
                .Where(f => f.FamiliaPadreId != null)
                .GroupBy(f => f.FamiliaPadreId!.Value)
                .ToDictionary(g => g.Key, g => g.Select(f => f.Id).ToList());

            var pendientes = new Queue<int>(raices);
            var cargadas = new HashSet<int>();
            var familias = new Dictionary<int, FamiliaPermiso>();
            var patentes = new Dictionary<int, PatentePermiso>();
            var enlaces = new List<(int Padre, int Hija)>();

            while (pendientes.TryDequeue(out var id))
            {
                if (!cargadas.Add(id)) continue;
                if (!catalogo.Familias.TryGetValue(id, out var familia)) continue;

                var componente = new FamiliaPermiso(familia);
                familias.Add(id, componente);
                if (catalogo.PatentesPorFamilia.TryGetValue(id, out var propias))
                    foreach (var patente in propias)
                    {
                        if (!patentes.TryGetValue(patente.Id, out var hoja))
                        {
                            hoja = new PatentePermiso(patente);
                            patentes.Add(patente.Id, hoja);
                        }
                        componente.Agregar(hoja);
                    }

                if (hijasPorPadre.TryGetValue(id, out var hijas))
                    foreach (var hija in hijas)
                    {
                        enlaces.Add((id, hija));
                        pendientes.Enqueue(hija);
                    }
            }

            // Conectar los nodos ya cargados permite reutilizarlos incluso en ciclos.
            // El recorrido Composite corta revisitas sin descartar otras ramas.
            foreach (var (padre, hija) in enlaces)
                if (familias.TryGetValue(hija, out var componente))
                    familias[padre].Agregar(componente);

            return raices.Where(familias.ContainsKey)
                .Select(id => (IComponentePermiso)familias[id]).ToList();
        }


        // =====================================
        // USUARIO + ROLES + FAMILIAS
        // =====================================

        private async Task<Usuario?>
            ObtenerUsuarioConPermisosAsync(
                int usuarioId)
        {
            return await _context.Usuarios
                // Sin seguimiento: el grafo rastreado conservaría roles ya revocados por otro contexto y la revalidación
                // dentro de una transacción vería permisos obsoletos.
                .AsNoTracking()
                .Include(u => u.Persona)
                    .ThenInclude(p => p.Roles)
                        .ThenInclude(pr => pr.Rol)
                            .ThenInclude(r => r.Familias)
                .FirstOrDefaultAsync(
                    u => u.Id == usuarioId &&
                         u.Activo &&
                         u.Persona.Activo);
        }

        private static bool EsAdministrador(Usuario usuario)
        {
            return usuario.Persona.Roles.Any(pr =>
                pr.FechaBaja == null &&
                pr.Rol.Activo &&
                pr.Rol.Nombre.Equals(
                    RolesSistema.ADMIN,
                    StringComparison.OrdinalIgnoreCase));
        }
    }
}
