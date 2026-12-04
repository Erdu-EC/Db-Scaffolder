using DbScaffolder.Common;
using DbScaffolder.Model;
using DbScaffolder.Planning;

namespace DbScaffolder.Scripting;

/// <summary>
/// Contenido de los scripts: un archivo por objeto y uno por tabla con datos. Las rutas las decide
/// <see cref="ScriptLayout"/>; el orden y la ubicación de las claves foráneas, el <see cref="ScaffoldPlan"/>.
/// </summary>
internal static class ScriptGenerator
{
    public static GenerationResult Generate(
        ScaffoldPlan plan,
        CatalogDetails details,
        DatabaseCatalog catalog,
        Diagnostics diagnostics,
        IReadOnlyList<SeedScript>? seeds = null)
    {
        var ordered = plan.Ordered;
        var seedScripts = (seeds ?? []).Where(seed => seed.Batches.Count > 0).ToList();
        var foreignKeysByHost = PlaceForeignKeys(plan, details);
        var schemaScripts = new List<GeneratedScript>();

        var schemas = ordered
            .Select(obj => obj.Name.Schema)
            .Where(schema => !string.Equals(schema, "dbo", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (schemas.Count > 0)
        {
            var content = new ScriptBuilder().Batch(DdlWriter.CreateSchemas(schemas)).Build();
            schemaScripts.Add(new GeneratedScript(ScriptLayout.SchemasPath(), content));
        }

        for (var index = 0; index < ordered.Count; index++)
        {
            var obj = ordered[index];
            var builder = new ScriptBuilder();

            switch (obj.Kind)
            {
                case DbObjectKind.Table:
                    foreach (var statement in DdlWriter.Table(obj.Name, details.Tables[obj.Id]))
                    {
                        builder.Batch(statement);
                    }

                    break;
                case DbObjectKind.TableType:
                    builder.Batch(DdlWriter.TableType(obj.Name, details.Tables[obj.Id]));
                    break;
                case DbObjectKind.AliasType:
                    builder.Batch(DdlWriter.AliasType(obj.Name, details.AliasTypes[obj.Id]));
                    break;
                case DbObjectKind.Sequence:
                    builder.Batch(DdlWriter.Sequence(obj.Name, details.Sequences[obj.Id]));
                    break;
                default:
                    AppendModule(builder, obj, details.Modules[obj.Id], catalog, diagnostics);

                    if (details.ViewIndexes.TryGetValue(obj.Id, out var viewIndexes))
                    {
                        foreach (var statement in DdlWriter.ViewIndexes(obj.Name, viewIndexes))
                        {
                            builder.Batch(statement);
                        }
                    }

                    break;
            }

            if (foreignKeysByHost.TryGetValue(obj.Id, out var foreignKeys))
            {
                foreach (var foreignKey in foreignKeys)
                {
                    var parent = catalog.Get(foreignKey.ParentId).Name;
                    var referenced = catalog.Get(foreignKey.ReferencedId).Name;

                    foreach (var statement in DdlWriter.ForeignKey(parent, referenced, foreignKey))
                    {
                        builder.Batch(statement);
                    }
                }
            }

            var isRoot = plan.Selection.Get(obj.Id).IsRoot;
            schemaScripts.Add(new GeneratedScript(
                ScriptLayout.ObjectPath(obj, plan.CreationRounds[obj.Id], isRoot),
                builder.Build()));
        }

        var seedResults = new List<GeneratedScript>();

        for (var index = 0; index < seedScripts.Count; index++)
        {
            var seed = seedScripts[index];
            var builder = new ScriptBuilder();

            foreach (var batch in seed.Batches)
            {
                builder.Batch(batch);
            }

            seedResults.Add(new GeneratedScript(ScriptLayout.SeedPath(seed.Name, plan.SeedRound(seed.Name)), builder.Build()));
        }

        return new GenerationResult(schemaScripts, seedResults);
    }

    private static Dictionary<DbObjectId, List<ForeignKeyDefinition>> PlaceForeignKeys(
        ScaffoldPlan plan,
        CatalogDetails details)
    {
        var creationOrder = plan.CreationIndex;
        var byHost = new Dictionary<DbObjectId, List<ForeignKeyDefinition>>();

        foreach (var table in plan.Ordered.Where(obj => obj.Kind == DbObjectKind.Table))
        {
            foreach (var foreignKey in details.Tables[table.Id].ForeignKeys)
            {
                var edge = new ForeignKeyEdge(foreignKey.Name, foreignKey.ParentId, foreignKey.ReferencedId);

                if (plan.HostOf(edge) is not { } host)
                {
                    continue;
                }

                if (!byHost.TryGetValue(host, out var list))
                {
                    list = [];
                    byHost[host] = list;
                }

                list.Add(foreignKey);
            }
        }

        // Orden estable: primero las de la tabla dueña del archivo, después las de otras tablas, por nombre.
        foreach (var (host, list) in byHost)
        {
            list.Sort((left, right) =>
            {
                var byOwner = (left.ParentId != host).CompareTo(right.ParentId != host);

                if (byOwner != 0)
                {
                    return byOwner;
                }

                var byParent = creationOrder[left.ParentId].CompareTo(creationOrder[right.ParentId]);
                return byParent != 0 ? byParent : StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name);
            });
        }

        return byHost;
    }

    private static void AppendModule(
        ScriptBuilder builder,
        DbObject obj,
        ModuleDefinition module,
        DatabaseCatalog catalog,
        Diagnostics diagnostics)
    {
        // sp_rename no actualiza sys.sql_modules: el texto seguiría creando el objeto con el nombre viejo.
        if (!module.Definition.Contains(obj.Name.Name, StringComparison.OrdinalIgnoreCase))
        {
            diagnostics.Warning($"The definition of {obj.Name} does not mention its own name (renamed with sp_rename?).");
        }

        if (!module.UsesAnsiNulls)
        {
            builder.Batch("SET ANSI_NULLS OFF;");
        }

        if (!module.UsesQuotedIdentifier)
        {
            builder.Batch("SET QUOTED_IDENTIFIER OFF;");
        }

        builder.Batch(module.Definition);

        if (!module.UsesAnsiNulls)
        {
            builder.Batch("SET ANSI_NULLS ON;");
        }

        if (!module.UsesQuotedIdentifier)
        {
            builder.Batch("SET QUOTED_IDENTIFIER ON;");
        }

        if (module.IsDisabledTrigger && obj.ParentObjectId is { } parent)
        {
            builder.Batch(DdlWriter.DisableTrigger(obj.Name, catalog.Get(DbObjectId.Object(parent)).Name));
        }
    }
}
