using DbScaffolder.Common;
using DbScaffolder.Model;

namespace DbScaffolder.Planning;

/// <summary>
/// Elige y ordena las tablas cuyos datos se extraen. Una tabla que referencia a otra por clave foránea se inserta
/// después de ella.
/// </summary>
internal static class SeedOrderer
{
    /// <summary>
    /// Las tablas de <paramref name="names"/>, en orden de inserción. Falla si alguno no es una tabla.
    /// </summary>
    public static IReadOnlyList<DbObject> Order(
        IReadOnlyList<ObjectName> names,
        DatabaseCatalog catalog,
        Diagnostics diagnostics)
    {
        var tables = new List<DbObject>();

        foreach (var name in names)
        {
            if (!catalog.TryFind(name, out var table))
            {
                throw new ConfigurationException($"'seedData': {name.Quoted} does not exist in the reference database.");
            }

            if (table.Kind != DbObjectKind.Table)
            {
                throw new ConfigurationException(
                    $"'seedData' can only list tables, but {table.Name} is a {table.Kind.Describe()}.");
            }

            tables.Add(table);
        }

        var ids = tables.Select(table => table.Id).ToHashSet();
        var pending = tables.ToDictionary(
            table => table.Id,
            table => catalog
                .GetForeignKeys(table.Id)
                .Where(edge => edge.Referenced != table.Id && ids.Contains(edge.Referenced))
                .Select(edge => edge.Referenced)
                .ToHashSet());
        var remaining = tables.OrderBy(table => table.Name, Comparer<ObjectName>.Create(DatabaseCatalog.CompareNames)).ToList();
        var ordered = new List<DbObject>();

        while (remaining.Count > 0)
        {
            var ready = remaining.Where(table => pending[table.Id].Count == 0).ToList();

            if (ready.Count == 0)
            {
                diagnostics.Warning(
                    "Foreign keys form a cycle between seed tables ("
                    + string.Join(", ", remaining.Select(table => table.Name))
                    + "); they are inserted by name and the script may fail if rows reference each other.");
                ordered.AddRange(remaining);
                break;
            }

            foreach (var table in ready)
            {
                ordered.Add(table);
                remaining.Remove(table);

                foreach (var set in pending.Values)
                {
                    set.Remove(table.Id);
                }
            }
        }

        return ordered;
    }

    public static IReadOnlyDictionary<DbObjectId, int> Rounds(
        IReadOnlyList<DbObject> ordered,
        DatabaseCatalog catalog)
    {
        return DependencyRoundCalculator.Calculate(
            ordered,
            table => table.Id,
            table => catalog.GetForeignKeys(table.Id)
                .Where(edge => edge.Referenced != table.Id)
                .Select(edge => edge.Referenced));
    }

    /// <summary>
    /// Avisa de las claves foráneas que sí se crean en el destino y apuntan a una tabla sin datos sembrados: si las
    /// filas de la semilla la referencian, el INSERT fallará.
    /// </summary>
    public static void WarnUnseededReferences(ScaffoldPlan plan, DatabaseCatalog catalog, Diagnostics diagnostics)
    {
        var seedIds = plan.SeedTables.Select(table => table.Id).ToHashSet();

        foreach (var table in plan.SeedTables)
        {
            foreach (var edge in catalog.GetForeignKeys(table.Id))
            {
                if (seedIds.Contains(edge.Referenced) || plan.HostOf(edge) is null)
                {
                    continue;
                }

                diagnostics.Warning(
                    $"Seed table {table.Name} has foreign key {edge.Name} to {catalog.Get(edge.Referenced).Name}, "
                    + "which has no seed data: the INSERT fails if the rows reference it. Add it to 'seedData'.");
            }
        }
    }
}
