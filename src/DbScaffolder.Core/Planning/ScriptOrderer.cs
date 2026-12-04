using DbScaffolder.Common;
using DbScaffolder.Model;

namespace DbScaffolder.Planning;

/// <summary>
/// Orden de creación de los objetos seleccionados (orden topológico). Las claves foráneas no cuentan como
/// dependencia: <see cref="ForeignKeyPlacement"/> las ubica después de crear ambas tablas, así que los ciclos entre
/// tablas no bloquean el orden.
/// </summary>
internal static class ScriptOrderer
{
    private static readonly Comparer<DbObject> Priority = Comparer<DbObject>.Create((left, right) =>
    {
        var byRank = left.Kind.Rank().CompareTo(right.Kind.Rank());

        if (byRank != 0)
        {
            return byRank;
        }

        var byName = DatabaseCatalog.CompareNames(left.Name, right.Name);
        return byName != 0 ? byName : left.Id.Value.CompareTo(right.Id.Value);
    });

    public static IReadOnlyList<DbObject> Order(Selection selection, DatabaseCatalog catalog, Diagnostics diagnostics)
    {
        var objects = selection.Objects.Select(selected => selected.Object).ToList();
        var pending = objects.ToDictionary(obj => obj.Id, _ => 0);
        var dependents = objects.ToDictionary(obj => obj.Id, _ => new List<DbObject>());

        foreach (var obj in objects)
        {
            foreach (var prerequisite in Prerequisites(obj, selection, catalog))
            {
                pending[obj.Id]++;
                dependents[prerequisite].Add(obj);
            }
        }

        var ready = new SortedSet<DbObject>(objects.Where(obj => pending[obj.Id] == 0), Priority);
        var remaining = new SortedSet<DbObject>(objects, Priority);
        var ordered = new List<DbObject>(objects.Count);

        while (remaining.Count > 0)
        {
            DbObject next;

            if (ready.Count > 0)
            {
                next = ready.Min!;
                ready.Remove(next);
            }
            else
            {
                // Ciclo: se rompe por el objeto de menor rango (funciones antes que tablas, etc.).
                next = remaining.Min!;
                diagnostics.Warning($"Circular dependency involving {next.Name}; it is created before some of its dependencies.");
            }

            remaining.Remove(next);
            ordered.Add(next);

            foreach (var dependent in dependents[next.Id])
            {
                pending[dependent.Id]--;

                if (pending[dependent.Id] == 0 && remaining.Contains(dependent))
                {
                    ready.Add(dependent);
                }
            }
        }

        return ordered;
    }

    public static IReadOnlyDictionary<DbObjectId, int> Rounds(
        IReadOnlyList<DbObject> ordered,
        Selection selection,
        DatabaseCatalog catalog,
        IReadOnlyDictionary<ForeignKeyEdge, DbObjectId?> foreignKeyHosts)
    {
        var selectedIds = ordered.Select(obj => obj.Id).ToHashSet();
        var foreignKeyPrerequisites = ordered.ToDictionary(obj => obj.Id, _ => new List<DbObjectId>());

        foreach (var (edge, host) in foreignKeyHosts)
        {
            if (host is null || edge.Parent == edge.Referenced)
            {
                continue;
            }

            var prerequisite = edge.Parent == host ? edge.Referenced : edge.Parent;

            if (selectedIds.Contains(prerequisite))
            {
                foreignKeyPrerequisites[host.Value].Add(prerequisite);
            }
        }

        return DependencyRoundCalculator.Calculate(
            ordered,
            obj => obj.Id,
            obj => Prerequisites(obj, selection, catalog).Concat(foreignKeyPrerequisites[obj.Id]));
    }

    private static IEnumerable<DbObjectId> Prerequisites(DbObject obj, Selection selection, DatabaseCatalog catalog)
    {
        foreach (var reference in catalog.GetReferences(obj.Id))
        {
            if (!selection.IsSelected(reference))
            {
                continue;
            }

            // Un procedimiento puede crearse aunque el procedimiento que invoca aún no exista (resolución diferida);
            // ignorar ese caso evita ciclos falsos entre procedimientos que se llaman entre sí.
            if (obj.Kind == DbObjectKind.Procedure && catalog.Get(reference).Kind == DbObjectKind.Procedure)
            {
                continue;
            }

            yield return reference;
        }

        if (obj.Kind == DbObjectKind.Trigger && obj.ParentObjectId is { } parent)
        {
            var parentId = DbObjectId.Object(parent);

            if (selection.IsSelected(parentId) && !catalog.GetReferences(obj.Id).Contains(parentId))
            {
                yield return parentId;
            }
        }
    }
}
