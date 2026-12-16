using Microsoft.EntityFrameworkCore;
using MecaniCar360.Models;

namespace MecaniCar360.Data
{
    /// <summary>
    /// División de una patente en patentes más finas sobre una base ya sembrada. Es una alta única e idempotente
    /// (se dispara por la ausencia de la patente nueva o la presencia de la antigua) y se autoverifica: cada rol
    /// debe conservar exactamente las mismas operaciones autorizadas (antes − vieja + nuevas). Si no, se
    /// lanza una excepción y la transacción del seed se revierte.
    /// </summary>
    public static class DivisionPatentes
    {
        /// <summary>Patentes efectivas (por herencia de familias activas) de cada rol, por nombre.</summary>
        public static Dictionary<string, HashSet<string>> EfectivasPorRol(MecaniCarContext context)
        {
            var familias = context.Familias.AsNoTracking().Select(f => new { f.Id, f.FamiliaPadreId, f.Activo }).ToList();
            var hijas = familias.Where(f => f.FamiliaPadreId != null)
                .GroupBy(f => f.FamiliaPadreId!.Value).ToDictionary(g => g.Key, g => g.Select(x => x.Id).ToList());
            var activas = familias.Where(f => f.Activo).Select(f => f.Id).ToHashSet();
            var patentesPorFamilia = context.FamiliaPatentes.AsNoTracking()
                .Where(fp => fp.Patente.Activo)
                .Select(fp => new { fp.FamiliaId, fp.Patente.Nombre }).ToList()
                .GroupBy(x => x.FamiliaId).ToDictionary(g => g.Key, g => g.Select(x => x.Nombre).ToList());
            var raices = context.RolFamilias.AsNoTracking()
                .Select(rf => new { Rol = rf.Rol.Nombre, rf.FamiliaId }).ToList()
                .GroupBy(x => x.Rol).ToDictionary(g => g.Key, g => g.Select(x => x.FamiliaId).ToList());
            var resultado = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var rol in context.Roles.AsNoTracking().Select(r => r.Nombre).ToList())
            {
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var visitadas = new HashSet<int>();
                var pila = new Stack<int>(raices.TryGetValue(rol, out var rs) ? rs : new List<int>());
                while (pila.Count > 0)
                {
                    var id = pila.Pop();
                    if (!activas.Contains(id) || !visitadas.Add(id)) continue;
                    if (patentesPorFamilia.TryGetValue(id, out var ps)) foreach (var p in ps) set.Add(p);
                    if (hijas.TryGetValue(id, out var hs)) foreach (var h in hs) pila.Push(h);
                }
                resultado[rol] = set;
            }
            return resultado;
        }

        /// <summary>
        /// Reemplaza <paramref name="vieja"/> por <paramref name="nuevas"/> (o las añade manteniéndola si
        /// <paramref name="conservarVieja"/>): toda familia que contenía la vieja recibe las nuevas, y las
        /// excepciones individuales se trasladan. Devuelve true si aplicó la división.
        /// </summary>
        internal static bool Dividir(MecaniCarContext context, string vieja, string[] nuevas, bool conservarVieja)
        {
            var existente = context.Patentes.FirstOrDefault(p => p.Nombre == vieja);
            if (existente == null) return false;

            var antes = EfectivasPorRol(context);
            foreach (var nombre in nuevas)
                if (!context.Patentes.Any(p => p.Nombre == nombre))
                    context.Patentes.Add(new Patente { Nombre = nombre, Activo = true });
            context.SaveChanges();

            var nuevasEnt = context.Patentes.Where(p => nuevas.Contains(p.Nombre)).ToList();
            var familiasConVieja = context.FamiliaPatentes.Where(fp => fp.PatenteId == existente.Id).Select(fp => fp.FamiliaId).ToList();
            foreach (var familiaId in familiasConVieja)
                foreach (var nueva in nuevasEnt)
                    if (!context.FamiliaPatentes.Any(fp => fp.FamiliaId == familiaId && fp.PatenteId == nueva.Id))
                        context.FamiliaPatentes.Add(new FamiliaPatente { FamiliaId = familiaId, PatenteId = nueva.Id });

            var excepciones = context.PersonaPatentes.Where(e => e.PatenteId == existente.Id).ToList();
            foreach (var e in excepciones)
            {
                foreach (var nueva in nuevasEnt)
                    if (!context.PersonaPatentes.Any(x => x.PersonaId == e.PersonaId && x.PatenteId == nueva.Id))
                        context.PersonaPatentes.Add(new PersonaPatente
                        {
                            PersonaId = e.PersonaId, PatenteId = nueva.Id, Efecto = e.Efecto, Motivo = e.Motivo,
                            FechaUtc = e.FechaUtc, OtorgadoPorUsuarioId = e.OtorgadoPorUsuarioId
                        });
            }
            if (!conservarVieja)
            {
                context.PersonaPatentes.RemoveRange(excepciones);
                context.FamiliaPatentes.RemoveRange(context.FamiliaPatentes.Where(fp => fp.PatenteId == existente.Id).ToList());
                context.Patentes.Remove(existente);
            }
            context.SaveChanges();

            var despues = EfectivasPorRol(context);
            foreach (var (rol, previas) in antes)
            {
                var esperado = new HashSet<string>(previas, StringComparer.OrdinalIgnoreCase);
                if (esperado.Contains(vieja))
                {
                    if (!conservarVieja) esperado.Remove(vieja);
                    foreach (var n in nuevas) esperado.Add(n);
                }
                if (!despues.TryGetValue(rol, out var real) || !real.SetEquals(esperado))
                    throw new InvalidOperationException(
                        $"La división de {vieja} alteraría las autorizaciones del rol {rol}; se revierte el seed.");
            }

            context.Auditorias.Add(new Auditoria
            {
                Accion = "CATALOGO_PATENTE_DIVIDIDA", Entidad = "Patente", EntidadId = existente.Id,
                Descripcion = $"{vieja} → {string.Join(", ", nuevas)}{(conservarVieja ? " (se conserva la original)" : "")}.",
                FechaUtc = DateTime.UtcNow, Fecha = DateTime.Now, Resultado = "Exito"
            });
            context.SaveChanges();
            return true;
        }
    }
}
