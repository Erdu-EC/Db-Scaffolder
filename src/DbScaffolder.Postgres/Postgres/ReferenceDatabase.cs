using DbScaffolder.Common;
using DbScaffolder.Model;
using Npgsql;

namespace DbScaffolder.Postgres;

internal sealed class ReferenceDatabase : IReferenceDatabase
{
    private readonly NpgsqlConnection _connection;
    private readonly CatalogGraphReader _graphReader;
    private readonly DefinitionReader _definitionReader;
    private readonly SeedReader _seedReader;

    private ReferenceDatabase(NpgsqlConnection connection)
    {
        _connection = connection;
        _graphReader = new CatalogGraphReader(connection);
        _definitionReader = new DefinitionReader(connection);
        _seedReader = new SeedReader(connection);
    }

    public string DatabaseName => _connection.Database;
    public string DataSource => _connection.DataSource;

    public static async Task<ReferenceDatabase> OpenAsync(string connectionString, CancellationToken cancellationToken)
    {
        NpgsqlConnection connection;
        try
        {
            connection = new NpgsqlConnection(connectionString);
        }
        catch (ArgumentException exception)
        {
            throw new ConfigurationException($"Invalid connection string: {exception.Message}", exception);
        }

        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = PostgresCommandRunner.CreateCommand(
                "SET default_transaction_read_only = on",
                connection);
            await command.ExecuteNonQueryAsync(cancellationToken);
            return new ReferenceDatabase(connection);
        }
        catch (NpgsqlException exception)
        {
            await connection.DisposeAsync();
            throw new DatabaseException($"database error: {exception.Message}", exception);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public Task<DatabaseCatalog> ReadCatalogAsync(CancellationToken cancellationToken)
    {
        return GuardAsync(() => _graphReader.ReadAsync(cancellationToken));
    }

    public Task<CatalogDetails> ReadDefinitionsAsync(
        DatabaseCatalog catalog,
        IReadOnlyList<DbObject> objects,
        Diagnostics diagnostics,
        CancellationToken cancellationToken)
    {
        return GuardAsync(() => _definitionReader.ReadAsync(objects, diagnostics, cancellationToken));
    }

    public Task<long> CountRowsAsync(ObjectName table, CancellationToken cancellationToken)
    {
        return GuardAsync(() => _seedReader.CountAsync(table, cancellationToken));
    }

    public Task<SeedTableData> ReadSeedRowsAsync(
        DbObject table,
        TableDefinition definition,
        Diagnostics diagnostics,
        CancellationToken cancellationToken)
    {
        return GuardAsync(() => _seedReader.ReadAsync(table, definition, diagnostics, cancellationToken));
    }

    public ValueTask DisposeAsync()
    {
        return _connection.DisposeAsync();
    }

    private static async Task<T> GuardAsync<T>(Func<Task<T>> read)
    {
        try
        {
            return await read();
        }
        catch (NpgsqlException exception)
        {
            throw new DatabaseException($"database error: {exception.Message}", exception);
        }
    }
}
