using DbScaffolder.Common;
using DbScaffolder.Model;
using Microsoft.Data.SqlClient;

namespace DbScaffolder.SqlServer;

/// <summary>
/// La base de referencia: dueña de la única conexión y de todas las lecturas. Solo ejecuta <c>SELECT</c>. Un
/// <see cref="SqlException"/> sale como <see cref="DatabaseException"/> (<c>database error: ...</c>, código 3).
/// </summary>
internal sealed class ReferenceDatabase : IReferenceDatabase
{
    private readonly SqlConnection _connection;
    private readonly CatalogGraphReader _graphReader;
    private readonly DefinitionReader _definitionReader;
    private readonly SeedReader _seedReader;

    private ReferenceDatabase(SqlConnection connection)
    {
        _connection = connection;
        _graphReader = new CatalogGraphReader(connection);
        _definitionReader = new DefinitionReader(connection);
        _seedReader = new SeedReader(connection);
    }

    public string DatabaseName
    {
        get
        {
            return _connection.Database;
        }
    }

    public string DataSource
    {
        get
        {
            return _connection.DataSource;
        }
    }

    /// <exception cref="DatabaseException">No se pudo abrir la conexión.</exception>
    public static async Task<ReferenceDatabase> OpenAsync(string connectionString, CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(connectionString);

        try
        {
            await connection.OpenAsync(cancellationToken);
            return new ReferenceDatabase(connection);
        }
        catch (SqlException exception)
        {
            await connection.DisposeAsync();
            throw new DatabaseException($"database error: {exception.Message}", exception);
        }
        catch (InvalidOperationException exception)
        {
            await connection.DisposeAsync();

            // SqlClient lanza InvalidOperationException al abrir la conexión (p. ej. pool agotado).
            throw new DatabaseException(exception.Message, exception);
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

    /// <summary>
    /// Definiciones completas, solo de <paramref name="objects"/>.
    /// </summary>
    public Task<CatalogDetails> ReadDefinitionsAsync(
        DatabaseCatalog catalog,
        IReadOnlyList<DbObject> objects,
        Diagnostics diagnostics,
        CancellationToken cancellationToken)
    {
        return GuardAsync(() => _definitionReader.ReadAsync(catalog, objects, diagnostics, cancellationToken));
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
        catch (SqlException exception)
        {
            throw new DatabaseException($"database error: {exception.Message}", exception);
        }
    }
}
