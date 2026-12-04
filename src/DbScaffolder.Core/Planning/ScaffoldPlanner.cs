using DbScaffolder.Common;
using DbScaffolder.Model;

namespace DbScaffolder.Planning;

/// <summary>
/// Calcula el <see cref="ScaffoldPlan"/>: selección, orden de creación, ubicación de las claves foráneas y orden
/// de las semillas. Función pura sobre el catálogo en memoria; no toca la base ni la consola.
/// </summary>
internal static class ScaffoldPlanner
{
    public static ScaffoldPlan Create(
        DatabaseCatalog catalog,
        ResolutionOptions options,
        IReadOnlyList<ObjectName> seedTableNames,
        Diagnostics diagnostics)
    {
        var selection = DependencyResolver.Resolve(catalog, options, diagnostics);
        var ordered = ScriptOrderer.Order(selection, catalog, diagnostics);
        var seedTables = SeedOrderer.Order(seedTableNames, catalog, diagnostics);
        var seedRounds = SeedOrderer.Rounds(seedTables, catalog);

        var creationIndex = new Dictionary<DbObjectId, int>(ordered.Count);

        for (var index = 0; index < ordered.Count; index++)
        {
            creationIndex[ordered[index].Id] = index;
        }

        var hosts = new Dictionary<ForeignKeyEdge, DbObjectId?>();
        var omitted = new List<ForeignKeyEdge>();

        foreach (var table in ordered.Where(obj => obj.Kind == DbObjectKind.Table))
        {
            foreach (var edge in catalog.GetForeignKeys(table.Id))
            {
                var host = ForeignKeyPlacement.Host(edge.Parent, edge.Referenced, selection, creationIndex);
                hosts[edge] = host;

                if (host is null)
                {
                    omitted.Add(edge);
                }
            }
        }

        var creationRounds = ScriptOrderer.Rounds(ordered, selection, catalog, hosts);
        var plan = new ScaffoldPlan(
            selection,
            ordered,
            creationIndex,
            creationRounds,
            hosts,
            omitted,
            seedTables,
            seedRounds);
        SeedOrderer.WarnUnseededReferences(plan, catalog, diagnostics);
        return plan;
    }
}
