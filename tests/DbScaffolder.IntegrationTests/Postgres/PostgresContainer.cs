using Npgsql;
using TUnit.Core.Interfaces;
using Testcontainers.PostgreSql;

namespace DbScaffolder.IntegrationTests.Postgres;

public sealed class PostgresContainer : IAsyncInitializer, IAsyncDisposable
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public Task InitializeAsync()
    {
        return _container.StartAsync();
    }

    public async Task<string> CreateDatabaseAsync(string name)
    {
        await using var connection = new NpgsqlConnection(_container.GetConnectionString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name.Replace("\"", "\"\"")}\"", connection);
        await command.ExecuteNonQueryAsync();

        var builder = new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = name
        };
        return builder.ConnectionString;
    }

    public ValueTask DisposeAsync()
    {
        return _container.DisposeAsync();
    }
}
