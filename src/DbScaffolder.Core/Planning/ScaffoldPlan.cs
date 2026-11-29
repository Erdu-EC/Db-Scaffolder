using DbScaffolder.Model;

namespace DbScaffolder.Planning;

/// <summary>
/// Todo lo que se decide antes de leer definiciones, calculado una sola vez: qué objetos se generan, en qué orden,
/// en qué script cae cada clave foránea y qué semillas se insertan. Inmutable; lo consumen el generador y los reportes.
/// </summary>
internal sealed class ScaffoldPlan
{
    private readonly IReadOnlyDictionary<ForeignKeyEdge, DbObjectId?> _foreignKeyHosts;

    public ScaffoldPlan(
        Selection selection,
        IReadOnlyList<DbObject> ordered,
        IReadOnlyDictionary<DbObjectId, int> creationIndex,
        IReadOnlyDictionary<ForeignKeyEdge, DbObjectId?> foreignKeyHosts,
        IReadOnlyList<ForeignKeyEdge> omittedForeignKeys,
        IReadOnlyList<DbObject> seedTables)
    {
        Selection = selection;
        Ordered = ordered;
        CreationIndex = creationIndex;
        _foreignKeyHosts = foreignKeyHosts;
        OmittedForeignKeys = omittedForeignKeys;
        SeedTables = seedTables;
    }

    public Selection Selection { get; }

    /// <summary>
    /// Objetos seleccionados en orden de creación.
    /// </summary>
    public IReadOnlyList<DbObject> Ordered { get; }

    /// <summary>
    /// Posición (desde 0) de cada objeto en <see cref="Ordered"/>.
    /// </summary>
    public IReadOnlyDictionary<DbObjectId, int> CreationIndex { get; }

    /// <summary>
    /// Claves foráneas de las tablas seleccionadas que no se pueden crear porque la tabla referenciada no se genera
    /// ni existe en el destino, en orden de creación de la tabla y luego del catálogo.
    /// </summary>
    public IReadOnlyList<ForeignKeyEdge> OmittedForeignKeys { get; }

    /// <summary>
    /// Tablas cuyos datos se extraen, en orden de inserción.
    /// </summary>
    public IReadOnlyList<DbObject> SeedTables { get; }

    /// <summary>
    /// Script (objeto) donde va la clave foránea, o <c>null</c> si se omite. Las claves del catálogo ya están
    /// calculadas; una que el catálogo no conoce (la base cambió entre lecturas) se calcula en el momento.
    /// </summary>
    public DbObjectId? HostOf(ForeignKeyEdge edge)
    {
        if (_foreignKeyHosts.TryGetValue(edge, out var host))
        {
            return host;
        }

        return ForeignKeyPlacement.Host(edge.Parent, edge.Referenced, Selection, CreationIndex);
    }
}
