using DbScaffolder.Model;
using Microsoft.Data.SqlClient;

namespace DbScaffolder.SqlServer;

/// <summary>
/// Lee el grafo de la base de referencia (qué objetos existen y cómo se referencian) como un
/// <see cref="DatabaseCatalog"/>. Solo ejecuta <c>SELECT</c> sobre vistas de catálogo (<c>sys.*</c>).
/// </summary>
internal sealed class CatalogGraphReader
{
    private readonly SqlConnection _connection;

    public CatalogGraphReader(SqlConnection connection)
    {
        _connection = connection;
    }

    public async Task<DatabaseCatalog> ReadAsync(CancellationToken cancellationToken)
    {
        var database = await Query(
            SqlQueries.Database,
            reader => (Name: reader.GetString(0), Collation: reader.GetString(1)),
            cancellationToken);

        var objects = await Query(SqlQueries.Objects, ReadObject, cancellationToken);
        var types = await Query(SqlQueries.Types, ReadType, cancellationToken);
        var dependencies = await Query(SqlQueries.Dependencies, ReadDependency, cancellationToken);
        var typeUsages = await Query(
            SqlQueries.TypeUsages,
            reader => new TypeUsageRow(reader.GetInt32(0), reader.GetInt32(1)),
            cancellationToken);
        var foreignKeys = await Query(
            SqlQueries.ForeignKeys,
            reader => new ForeignKeyRow(reader.GetString(0), reader.GetInt32(1), reader.GetInt32(2)),
            cancellationToken);

        return DatabaseCatalog.Create(
            database[0].Name,
            database[0].Collation,
            objects,
            types,
            dependencies,
            typeUsages,
            foreignKeys);
    }

    private static ObjectRow ReadObject(SqlDataReader reader)
    {
        return new ObjectRow(
            reader.GetInt32(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetInt32(4));
    }

    private static TypeRow ReadType(SqlDataReader reader)
    {
        return new TypeRow(
            reader.GetInt32(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetBoolean(3),
            reader.GetBoolean(4),
            reader.GetNullableInt32(5));
    }

    private static DependencyRow ReadDependency(SqlDataReader reader)
    {
        return new DependencyRow(
            reader.GetInt32(0),
            reader.GetByte(1) == 6 ? DbObjectClass.Type : DbObjectClass.Object,
            reader.GetNullableInt32(2),
            reader.GetNullableString(3),
            reader.GetString(4),
            reader.GetNullableString(5),
            reader.GetNullableString(6));
    }

    private Task<List<T>> Query<T>(string queryName, Func<SqlDataReader, T> map, CancellationToken cancellationToken)
    {
        return SqlCommandRunner.ReadAsync(_connection, SqlQueries.Get(queryName), map, cancellationToken);
    }
}
