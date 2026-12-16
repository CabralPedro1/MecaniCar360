using MecaniCar360.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace MecaniCar360.Data
{
    /// <summary>La combinación CLIENTE + cualquier otro rol vigente está prohibida (regla de dominio).</summary>
    public sealed class ExclusividadClienteException(string mensaje) : InvalidOperationException(mensaje) { }

    /// <summary>
    /// Regla única y reutilizable: el rol CLIENTE es mutuamente excluyente con todo otro rol (ADMIN, CAJA, MECANICO, STOCK y
    /// cualquier rol interno futuro). Se aplica (1) como función pura para decidir autorizaciones y (2) como guarda del
    /// coordinador de persistencia, DENTRO de la transacción de guardado y bajo bloqueo de la fila de la persona, de modo que
    /// ningún servicio, controlador ni llamada directa pueda persistir la combinación, ni dos asignaciones concurrentes.
    /// </summary>
    public static class ReglaExclusividadCliente
    {
        public const string Mensaje = "CLIENTE es excluyente: una persona con rol CLIENTE no puede tener ningún rol interno, y una persona con roles internos no puede ser CLIENTE.";

        public static bool EsCliente(string nombreRol) => string.Equals(nombreRol, RolesSistema.CLIENTE, StringComparison.OrdinalIgnoreCase);

        /// <summary>Verdadero si los roles VIGENTES mezclan CLIENTE con cualquier otro.</summary>
        public static bool EsCombinacionIncompatible(IEnumerable<string> nombresDeRolesVigentes)
        {
            var nombres = nombresDeRolesVigentes.ToList();
            return nombres.Any(EsCliente) && nombres.Any(n => !EsCliente(n));
        }

        /// <summary>
        /// Guarda de persistencia: valida, sobre el historial completo de asignaciones de la persona, los guardados que agregan o
        /// reactivan una asignación. No evalúa grupos que sólo retiran roles (permite regularizar combinaciones heredadas).
        /// </summary>
        internal static async Task VerificarAsync(MecaniCarContext db, IReadOnlyCollection<EntityEntry> entradas, CancellationToken ct)
        {
            var seguidas = db.ChangeTracker.Entries<PersonaRol>().Where(e => e.State != EntityState.Deleted).ToList();
            var grupos = entradas.Where(e => e.Entity is PersonaRol && e.State is EntityState.Added or EntityState.Modified)
                .Select(e => (PersonaRol)e.Entity)
                .Where(pr => pr.FechaBaja == null)
                .Select(pr => pr.PersonaId).Distinct().ToList();
            foreach (var personaId in grupos)
            {
                // La identidad es exclusiva también en el HISTORIAL: retirar un rol no habilita pasar de cliente a empleado ni viceversa.
                var enMemoria = seguidas.Where(e => e.Entity.PersonaId == personaId)
                    .Select(e => e.Entity.RolId).ToHashSet();
                var rolesBd = new HashSet<int>();
                if (personaId > 0)
                {
                    // Serializa asignaciones concurrentes sobre la misma persona (misma fila que bloquea la administración de roles).
                    await db.Database.SqlQuery<int>($"SELECT [Id] AS [Value] FROM [Personas] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {personaId}")
                        .ToListAsync(ct).ConfigureAwait(false);
                    var tracked = seguidas.Where(e => e.Entity.PersonaId == personaId).Select(e => e.Entity.RolId).ToHashSet();
                    rolesBd = (await db.PersonaRoles.AsNoTracking().Where(pr => pr.PersonaId == personaId)
                        .Select(pr => pr.RolId).ToListAsync(ct).ConfigureAwait(false)).Where(r => !tracked.Contains(r)).ToHashSet();
                }
                var ids = enMemoria.Concat(rolesBd).Distinct().ToList();
                var nombres = await db.Roles.AsNoTracking().Where(r => ids.Contains(r.Id)).Select(r => new { r.Nombre, r.EsRolCliente })
                    .ToListAsync(ct).ConfigureAwait(false);
                var vigentes = nombres.Select(r => r.EsRolCliente ? RolesSistema.CLIENTE : r.Nombre).ToList();
                if (EsCombinacionIncompatible(vigentes)) throw new ExclusividadClienteException(Mensaje);
            }
        }
    }
}
