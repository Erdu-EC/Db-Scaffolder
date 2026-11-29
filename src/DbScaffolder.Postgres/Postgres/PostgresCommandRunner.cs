using Npgsql;

namespace DbScaffolder.Postgres;

internal static class PostgresCommandRunner
{
    internal const int CommandTimeoutSeconds = 300;

    public static NpgsqlCommand CreateCommand(string sql, NpgsqlConnection connection)
    {
        return new NpgsqlCommand(sql, connection) { CommandTimeout = CommandTimeoutSeconds };
    }

    public static async Task<List<T>> ReadAsync<T>(
        NpgsqlConnection connection,
        string sql,
        Func<NpgsqlDataReader, T> map,
        CancellationToken cancellationToken,
        params (string Name, object Value)[] parameters)
    {
        await using var command = CreateCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<T>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(map(reader));
        }

        return rows;
    }
}
