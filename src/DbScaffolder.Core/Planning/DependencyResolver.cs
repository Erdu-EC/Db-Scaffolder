using DbScaffolder.Common;
using DbScaffolder.Model;

namespace DbScaffolder.Planning;

/// <summary>
/// Calcula el cierre de dependencias de las semillas: lo que las semillas necesitan para poder crearse y
/// funcionar, y nada más.
/// </summary>
internal static class DependencyResolver
{
    public static Selection Resolve(DatabaseCatalog catalog, ResolutionOptions options, Diagnostics diagnostics)
    {
        var excluded = ResolveExclusions(catalog, options, diagnostics);
        var roots = ResolveRoots(catalog, options, excluded);

        var selected = new List<SelectedObject>();
        var selectedIds = new HashSet<DbObjectId>();
        var queue = new Queue<DbObject>();

        void Add(DbObject obj, SelectionReason reason, DbObject? origin)
        {
            if (selectedIds.Contains(obj.Id) || excluded.Contains(obj.Id))
            {
                return;
            }

            if (obj.Kind == DbObjectKind.Unsupported)
            {
                diagnostics.Warning(
                    $"{origin?.Name} references {obj.Name} (type {obj.TypeCode}), which cannot be scripted; it is skipped.");
                return;
            }

            selectedIds.Add(obj.Id);
            selected.Add(new SelectedObject(obj, reason, origin));
            queue.Enqueue(obj);
        }

        foreach (var root in roots)
        {
            Add(root, SelectionReason.Root, null);
        }

        while (queue.TryDequeue(out var current))
        {
            foreach (var reference in catalog.GetReferences(current.Id))
            {
                Add(catalog.Get(reference), SelectionReason.ReferencedBy, current);
            }

            // Un trigger no puede existir sin su tabla o vista.
            if (current.Kind == DbObjectKind.Trigger
                && current.ParentObjectId is { } parentId
                && catalog.TryGet(DbObjectId.Object(parentId), out var parent))
            {
                Add(parent, SelectionReason.ParentOf, current);
            }

            if (options.IncludeTriggers && current.Kind is DbObjectKind.Table or DbObjectKind.View)
            {
                foreach (var trigger in catalog.GetTriggers(current.Id))
                {
                    Add(catalog.Get(trigger), SelectionReason.TriggerOf, current);
                }
            }

            if (options.FollowForeignKeys && current.Kind == DbObjectKind.Table)
            {
                foreach (var foreignKey in catalog.GetForeignKeys(current.Id))
                {
                    Add(catalog.Get(foreignKey.Referenced), SelectionReason.ForeignKeyOf, current);
                }
            }
        }

        foreach (var item in selected)
        {
            foreach (var external in catalog.GetExternalReferences(item.Object.Id))
            {
                diagnostics.Warning($"{item.Object.Name} references {external} in another database; it is not generated.");
            }
        }

        return new Selection(selected, excluded);
    }

    private static HashSet<DbObjectId> ResolveExclusions(
        DatabaseCatalog catalog,
        ResolutionOptions options,
        Diagnostics diagnostics)
    {
        var excluded = new HashSet<DbObjectId>();

        foreach (var name in options.Exclude)
        {
            if (catalog.TryFind(name, out var obj))
            {
                excluded.Add(obj.Id);
            }
            else
            {
                diagnostics.Warning($"Excluded object {name} does not exist in the reference database.");
            }
        }

        return excluded;
    }

    private static List<DbObject> ResolveRoots(
        DatabaseCatalog catalog,
        ResolutionOptions options,
        HashSet<DbObjectId> excluded)
    {
        var roots = new List<DbObject>();
        var errors = new List<string>();

        foreach (var obj in catalog.FindScaffoldableObjectsInSchemas(
                     new HashSet<string>(options.RootSchemas, StringComparer.OrdinalIgnoreCase),
                     options.IncludeAllScaffoldableObjects))
        {
            if (!excluded.Contains(obj.Id))
            {
                roots.Add(obj);
            }
        }

        foreach (var name in options.Roots)
        {
            if (!catalog.TryFind(name, out var obj))
            {
                errors.Add($"declared object {name} does not exist");
            }
            else if (obj.Kind == DbObjectKind.Unsupported)
            {
                errors.Add($"declared object {name} is a {obj.TypeCode} object, which cannot be scripted");
            }
            else if (excluded.Contains(obj.Id))
            {
                errors.Add($"declared object {name} is also excluded");
            }
            else
            {
                roots.Add(obj);
            }
        }

        if (errors.Count > 0)
        {
            throw new ConfigurationException(
                $"Invalid declared objects for database '{catalog.DatabaseName}': {string.Join("; ", errors)}.");
        }

        return roots;
    }
}
