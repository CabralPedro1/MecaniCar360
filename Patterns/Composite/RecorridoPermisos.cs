namespace MecaniCar360.Patterns.Composite
{
    internal static class RecorridoPermisos
    {
        // Origen de cada patente: nombres de las familias activas que la contienen directamente. Aditivo: no altera
        // el cálculo de patentes efectivas; sólo informa de dónde proviene cada una (pantalla de permisos individuales).
        internal static Dictionary<string, SortedSet<string>> ObtenerOrigenes(IEnumerable<IComponentePermiso> raices)
        {
            var origenes = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
            var pendientes = new Stack<IComponentePermiso>(raices.Reverse());
            var visitados = new HashSet<IComponentePermiso>(ReferenceEqualityComparer.Instance);
            while (pendientes.TryPop(out var componente))
            {
                if (!visitados.Add(componente) || componente is not FamiliaPermiso familia || !familia.Activo) continue;
                foreach (var hijo in familia.Componentes)
                {
                    if (hijo is PatentePermiso patente && patente.Activo)
                    {
                        if (!origenes.TryGetValue(patente.Nombre, out var set))
                            origenes[patente.Nombre] = set = new SortedSet<string>(StringComparer.Ordinal);
                        set.Add(familia.Nombre);
                    }
                    else pendientes.Push(hijo);
                }
            }
            return origenes;
        }

        // Todo el estado pertenece a esta enumeración, nunca a otro usuario/request.
        internal static IEnumerable<string> ObtenerPatentes(IEnumerable<IComponentePermiso> raices)
        {
            var pendientes = new Stack<IComponentePermiso>(raices.Reverse());
            var visitados = new HashSet<IComponentePermiso>(ReferenceEqualityComparer.Instance);
            var nombres = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            while (pendientes.TryPop(out var componente))
            {
                // La identidad por referencia no mezcla IDs de familias y patentes.
                if (!visitados.Add(componente)) continue;

                switch (componente)
                {
                    case PatentePermiso patente when patente.Activo:
                        if (nombres.Add(patente.Nombre)) yield return patente.Nombre;
                        break;
                    case FamiliaPermiso familia when familia.Activo:
                        var hijos = familia.Componentes;
                        for (var i = hijos.Count - 1; i >= 0; i--)
                            pendientes.Push(hijos[i]);
                        break;
                }
            }
        }
    }
}
