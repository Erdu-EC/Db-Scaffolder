using DbScaffolder.Common;
using DbScaffolder.Model;
using Microsoft.Data.SqlClient;

namespace DbScaffolder.SqlServer;

/// <summary>
/// Lee las definiciones completas (tablas, índices, módulos, secuencias y tipos alias) de los objetos seleccionados.
/// Solo ejecuta <c>SELECT</c> sobre vistas de catálogo (<c>sys.*</c>).
/// </summary>
internal sealed class DefinitionReader
{
    private readonly SqlConnection _connection;

    public DefinitionReader(SqlConnection connection)
    {
        _connection = connection;
    }

    /// <summary>
    /// Lee las definiciones solo de <paramref name="objects"/>.
    /// </summary>
    public async Task<CatalogDetails> ReadAsync(
        DatabaseCatalog catalog,
        IReadOnlyList<DbObject> objects,
        Diagnostics diagnostics,
        CancellationToken cancellationToken)
    {
        var details = new CatalogDetails();

        // Las columnas e índices de un tipo tabla cuelgan de su objeto interno (type_table_object_id).
        var tableOwners = new Dictionary<int, DbObject>();
        var modules = new Dictionary<int, DbObject>();
        var sequences = new Dictionary<int, DbObject>();
        var aliasTypes = new Dictionary<int, DbObject>();
        var views = new Dictionary<int, DbObject>();

        foreach (var obj in objects)
        {
            switch (obj.Kind)
            {
                case DbObjectKind.Table:
                    tableOwners[obj.Id.Value] = obj;
                    break;
                case DbObjectKind.TableType when obj.TypeTableObjectId is { } typeTableObjectId:
                    tableOwners[typeTableObjectId] = obj;
                    break;
                case DbObjectKind.Sequence:
                    sequences[obj.Id.Value] = obj;
                    break;
                case DbObjectKind.AliasType:
                    aliasTypes[obj.Id.Value] = obj;
                    break;
                default:
                    if (obj.IsModule)
                    {
                        modules[obj.Id.Value] = obj;
                    }

                    if (obj.Kind == DbObjectKind.View)
                    {
                        views[obj.Id.Value] = obj;
                    }

                    break;
            }
        }

        await ReadTablesAsync(catalog, tableOwners, details, diagnostics, cancellationToken);
        await ReadModulesAsync(modules, details, cancellationToken);
        await ReadViewIndexesAsync(views, details, diagnostics, cancellationToken);
        await ReadSequencesAsync(sequences, details, cancellationToken);
        await ReadAliasTypesAsync(aliasTypes, details, cancellationToken);

        return details;
    }

    private async Task ReadTablesAsync(
        DatabaseCatalog catalog,
        Dictionary<int, DbObject> owners,
        CatalogDetails details,
        Diagnostics diagnostics,
        CancellationToken cancellationToken)
    {
        if (owners.Count == 0)
        {
            return;
        }

        var options = await QueryAsync(
            SqlQueries.Tables,
            owners.Keys,
            reader => (ObjectId: reader.GetInt32(0), Temporal: reader.GetByte(1), MemoryOptimized: reader.GetBoolean(2)),
            cancellationToken);

        foreach (var option in options)
        {
            var name = owners[option.ObjectId].Name;

            if (option.Temporal != 0)
            {
                diagnostics.Warning(
                    $"{name} is a system-versioned (temporal) table; it is generated as a regular table.");
            }

            if (option.MemoryOptimized)
            {
                diagnostics.Warning($"{name} is memory-optimized; it is generated as a disk-based table.");
            }
        }

        var columns = await QueryAsync(
            SqlQueries.Columns,
            owners.Keys,
            reader => (ObjectId: reader.GetInt32(0), Column: DefinitionMappers.ReadColumn(reader, catalog.DefaultCollation)),
            cancellationToken);
        var indexesByOwner = await ReadIndexesAsync(owners, diagnostics, cancellationToken);
        var checks = await QueryAsync(SqlQueries.Checks, owners.Keys, DefinitionMappers.ReadCheck, cancellationToken);
        var foreignKeyColumns = await QueryAsync(
            SqlQueries.ForeignKeyColumns,
            owners.Keys,
            DefinitionMappers.ReadForeignKeyColumn,
            cancellationToken);

        foreach (var (objectId, owner) in owners)
        {
            details.Tables[owner.Id] = new TableDefinition(
                columns.Where(row => row.ObjectId == objectId).Select(row => row.Column).ToList(),
                indexesByOwner.TryGetValue(objectId, out var tableIndexes) ? tableIndexes : [],
                checks.Where(row => row.ObjectId == objectId).Select(row => row.Check).ToList(),
                DefinitionMappers.BuildForeignKeys(objectId, foreignKeyColumns));
        }
    }

    /// <summary>
    /// Índices de las tablas, tipos tabla o vistas <paramref name="owners"/>, por id de objeto.
    /// </summary>
    private async Task<Dictionary<int, List<IndexDefinition>>> ReadIndexesAsync(
        Dictionary<int, DbObject> owners,
        Diagnostics diagnostics,
        CancellationToken cancellationToken)
    {
        var indexes = await QueryAsync(SqlQueries.Indexes, owners.Keys, DefinitionMappers.ReadIndex, cancellationToken);
        var indexColumns = await QueryAsync(
            SqlQueries.IndexColumns,
            owners.Keys,
            DefinitionMappers.ReadIndexColumn,
            cancellationToken);
        var columnsByIndex = indexColumns.ToLookup(column => (column.ObjectId, column.IndexId));
        var result = new Dictionary<int, List<IndexDefinition>>();

        foreach (var (objectId, owner) in owners)
        {
            result[objectId] = DefinitionMappers.BuildIndexes(objectId, owner, indexes, columnsByIndex, diagnostics);
        }

        return result;
    }

    /// <summary>
    /// Los índices de una vista (vista indexada) se crean después de la vista; sin ellos <c>WITH (NOEXPAND)</c> falla.
    /// </summary>
    private async Task ReadViewIndexesAsync(
        Dictionary<int, DbObject> views,
        CatalogDetails details,
        Diagnostics diagnostics,
        CancellationToken cancellationToken)
    {
        if (views.Count == 0)
        {
            return;
        }

        var indexes = await ReadIndexesAsync(views, diagnostics, cancellationToken);

        foreach (var (objectId, definitions) in indexes.Where(pair => pair.Value.Count > 0))
        {
            details.ViewIndexes[views[objectId].Id] = definitions;
        }
    }

    private async Task ReadModulesAsync(
        Dictionary<int, DbObject> modules,
        CatalogDetails details,
        CancellationToken cancellationToken)
    {
        if (modules.Count == 0)
        {
            return;
        }

        var rows = await QueryAsync(SqlQueries.Modules, modules.Keys, DefinitionMappers.ReadModule, cancellationToken);

        foreach (var row in rows)
        {
            if (row.Definition is null)
            {
                throw new DatabaseException(
                    $"The definition of {modules[row.ObjectId].Name} is not readable: the object is encrypted or the "
                    + "login lacks VIEW DEFINITION permission.");
            }

            details.Modules[modules[row.ObjectId].Id] = new ModuleDefinition(
                row.Definition,
                row.AnsiNulls,
                row.QuotedIdentifier,
                row.IsDisabled);
        }
    }

    private async Task ReadSequencesAsync(
        Dictionary<int, DbObject> sequences,
        CatalogDetails details,
        CancellationToken cancellationToken)
    {
        if (sequences.Count == 0)
        {
            return;
        }

        var rows = await QueryAsync(SqlQueries.Sequences, sequences.Keys, DefinitionMappers.ReadSequence, cancellationToken);

        foreach (var row in rows)
        {
            details.Sequences[sequences[row.ObjectId].Id] = row.Sequence;
        }
    }

    private async Task ReadAliasTypesAsync(
        Dictionary<int, DbObject> aliasTypes,
        CatalogDetails details,
        CancellationToken cancellationToken)
    {
        if (aliasTypes.Count == 0)
        {
            return;
        }

        var rows = await QueryAsync(SqlQueries.AliasTypes, aliasTypes.Keys, DefinitionMappers.ReadAliasType, cancellationToken);

        foreach (var row in rows)
        {
            details.AliasTypes[aliasTypes[row.UserTypeId].Id] = row.Alias;
        }
    }

    private Task<List<T>> QueryAsync<T>(
        string queryName,
        IEnumerable<int> ids,
        Func<SqlDataReader, T> map,
        CancellationToken cancellationToken)
    {
        return SqlCommandRunner.ReadAsync(
            _connection,
            SqlQueries.Get(queryName),
            map,
            cancellationToken,
            SqlCommandRunner.IdsParameter(ids));
    }
}
