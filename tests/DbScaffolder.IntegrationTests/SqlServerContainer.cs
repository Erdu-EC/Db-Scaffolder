using Microsoft.Data.SqlClient;
using TUnit.Core.Interfaces;
using Testcontainers.MsSql;

namespace DbScaffolder.IntegrationTests;

/// <summary>
/// SQL Server desechable para las pruebas de ida y vuelta. Nunca se usa la base de referencia real.
/// </summary>
public sealed class SqlServerContainer : IAsyncInitializer, IAsyncDisposable
{
    private const string SqlServerImage = "mcr.microsoft.com/mssql/server:2022-latest";

    private readonly MsSqlContainer _container = new MsSqlBuilder(SqlServerImage).Build();

    public Task InitializeAsync()
    {
        return _container.StartAsync();
    }

    public async Task<string> CreateDatabaseAsync(string name)
    {
        await using (var connection = new SqlConnection(_container.GetConnectionString()))
        {
            await connection.OpenAsync();
            await using var command = new SqlCommand($"CREATE DATABASE [{name}]", connection);
            await command.ExecuteNonQueryAsync();
        }

        return new SqlConnectionStringBuilder(_container.GetConnectionString()) { InitialCatalog = name }.ConnectionString;
    }

    public async ValueTask DisposeAsync()
    {
        await _container.DisposeAsync();
    }
}
