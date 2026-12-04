using DbScaffolder.Model;

namespace DbScaffolder.Planning;

/// <param name="Roots">
/// Objetos que el proyecto usa directamente: los del manifiesto y las tablas seleccionadas en <c>scaffold</c>.
/// </param>
/// <param name="RootSchemas">Esquemas completos seleccionados por una entrada de <c>scaffold</c>.</param>
/// <param name="IncludeAllScaffoldableObjects">
/// Indica que una configuración sin filtros selecciona todos los objetos que EF puede escaffoldar.
/// </param>
/// <param name="Exclude">Objetos que ya existen en la base destino (creados por otro medio).</param>
internal sealed record ResolutionOptions(
    IReadOnlyList<ObjectName> Roots,
    IReadOnlyList<ObjectName> Exclude,
    bool FollowForeignKeys,
    bool IncludeTriggers,
    IReadOnlyList<string> RootSchemas,
    bool IncludeAllScaffoldableObjects
);

internal enum SelectionReason
{
    Root,
    ReferencedBy,
    TriggerOf,
    ParentOf,
    ForeignKeyOf
}

/// <param name="Origin">Objeto que provocó la inclusión (nulo en las semillas).</param>
internal sealed record SelectedObject(DbObject Object, SelectionReason Reason, DbObject? Origin = null)
{
    public bool IsRoot
    {
        get
        {
            return Reason == SelectionReason.Root;
        }
    }
}

internal sealed class Selection
{
    private readonly Dictionary<DbObjectId, SelectedObject> _selected;
    private readonly HashSet<DbObjectId> _excluded;

    public Selection(
        IReadOnlyList<SelectedObject> objects,
        IEnumerable<DbObjectId> excluded)
    {
        Objects = objects;
        _selected = objects.ToDictionary(selected => selected.Object.Id);
        _excluded = [.. excluded];
    }

    /// <summary>
    /// En el orden en que se descubrieron.
    /// </summary>
    public IReadOnlyList<SelectedObject> Objects { get; }

    public bool IsSelected(DbObjectId id)
    {
        return _selected.ContainsKey(id);
    }

    public bool IsExcluded(DbObjectId id)
    {
        return _excluded.Contains(id);
    }

    public SelectedObject Get(DbObjectId id)
    {
        return _selected[id];
    }
}
