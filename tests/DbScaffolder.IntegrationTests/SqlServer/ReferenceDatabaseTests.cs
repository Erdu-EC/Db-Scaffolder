using DbScaffolder.Common;
using DbScaffolder.Model;
using DbScaffolder.SqlServer;
using Microsoft.Data.SqlClient;

namespace DbScaffolder.IntegrationTests.SqlServer;

[Category("Integration")]
[ClassDataSource<SqlServerContainer>(Shared = SharedType.PerTestSession)]
public sealed class ReferenceDatabaseTests(SqlServerContainer sqlServer)
{
    [Test]
    public async Task ReadCatalog_ListsTheObjectsAndExposesTheConnection_ProducesExpectedResult()
    {
        var connectionString = await sqlServer.CreateDatabaseAsync("RefCatalog");
        await ExecuteAsync(connectionString, "CREATE TABLE dbo.Account (Id int NOT NULL CONSTRAINT PK_Account PRIMARY KEY)");

        await using var database = await ReferenceDatabase.OpenAsync(connectionString, CancellationToken.None);
        var catalog = await database.ReadCatalogAsync(CancellationToken.None);

        await Assert.That(database.DatabaseName).IsEqualTo("RefCatalog");
        await Assert.That(catalog.DatabaseName).IsEqualTo("RefCatalog");
        await Assert.That(catalog.TryFind(ObjectName.Parse("dbo.Account"), out _)).IsTrue();
    }

    [Test]
    public async Task IdLists_AnEmptyListMatchesNothingAndAHugeOneIsASingleStatement_ProducesExpectedResult()
    {
        var connectionString = await sqlServer.CreateDatabaseAsync("RefIds");
        await ExecuteAsync(connectionString, "CREATE TABLE dbo.Account (Id int NOT NULL)");
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        var tableId = (int)(await ScalarAsync(connection, "SELECT OBJECT_ID('dbo.Account')"))!;

        var none = await Tables(connection, []);
        var huge = await Tables(connection, Enumerable.Range(1, 5_000).Append(tableId));

        await Assert.That(none).IsEmpty();
        await Assert.That(huge).IsEquivalentTo([tableId]);
    }

    [Test]
    public async Task ReadDefinitions_AnObjectWithoutKindsToReadReturnsEmptyDetails_ThrowsOrReportsExpectedFailure()
    {
        var connectionString = await sqlServer.CreateDatabaseAsync("RefEmpty");
        await using var database = await ReferenceDatabase.OpenAsync(connectionString, CancellationToken.None);
        var catalog = await database.ReadCatalogAsync(CancellationToken.None);

        var details = await database.ReadDefinitionsAsync(catalog, [], new Diagnostics(), CancellationToken.None);

        await Assert.That(details.Tables).IsEmpty();
        await Assert.That(details.Modules).IsEmpty();
    }

    [Test]
    public async Task Open_AnUnreachableServerFailsAsADatabaseException_ThrowsOrReportsExpectedFailure()
    {
        var connectionString = new SqlConnectionStringBuilder
        {
            DataSource = "127.0.0.1,1",
            ConnectTimeout = 2,
            ConnectRetryCount = 0,
            TrustServerCertificate = true
        }.ConnectionString;

        DatabaseException? failure = null;

        try
        {
            await using var database = await ReferenceDatabase.OpenAsync(connectionString, CancellationToken.None);
        }
        catch (DatabaseException exception)
        {
            failure = exception;
        }

        await Assert.That(failure).IsNotNull();
        await Assert.That(failure!.Message).StartsWith("database error: ");
    }

    private static async Task<List<int>> Tables(SqlConnection connection, IEnumerable<int> ids)
    {
        return await SqlCommandRunner.ReadAsync(
            connection,
            SqlQueries.Get(SqlQueries.Tables),
            reader => reader.GetInt32(0),
            CancellationToken.None,
            SqlCommandRunner.IdsParameter(ids));
    }

    private static async Task<object?> ScalarAsync(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
