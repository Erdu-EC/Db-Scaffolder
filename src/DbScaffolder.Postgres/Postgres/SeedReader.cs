using System.Globalization;
using DbScaffolder.Common;
using DbScaffolder.Model;
using Npgsql;

namespace DbScaffolder.Postgres;

internal sealed class SeedReader(NpgsqlConnection connection)
{
    private readonly NpgsqlConnection _connection = connection;

    public async Task<long> CountAsync(ObjectName table, CancellationToken cancellationToken)
    {
        await using var command = PostgresCommandRunner.CreateCommand(
            $"SELECT COUNT(*) FROM {Qualified(table)}",
            _connection);
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    public async Task<SeedTableData> ReadAsync(
        DbObject table,
        TableDefinition definition,
        Diagnostics diagnostics,
        CancellationToken cancellationToken)
    {
        var columns = definition.Columns.Where(column => column.Computed is null).ToList();
        var projection = string.Join(", ", columns.Select(column => Quote(column.Name)));
        var order = OrderBy(definition, columns);
        await using var command = PostgresCommandRunner.CreateCommand(
            $"SELECT {projection} FROM {Qualified(table.Name)}{order}", _connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var supported = new List<(SeedColumn Column, int Ordinal)>();

        for (var ordinal = 0; ordinal < columns.Count; ordinal++)
        {
            var type = reader.GetDataTypeName(ordinal).ToLowerInvariant();
            if (PostgresSeedLiteral.IsSupported(type))
            {
                supported.Add((new SeedColumn(columns[ordinal].Name, type, columns[ordinal].Identity is not null), ordinal));
            }
            else
            {
                diagnostics.Warning(
                    $"{table.Name}.{columns[ordinal].Name} has type '{type}', which seeds do not support: "
                    + "the column is left out of the INSERT.");
            }
        }

        var rows = new List<IReadOnlyList<object?>>();
        while (await reader.ReadAsync(cancellationToken))
        {
            SeedDataLimit.EnsureNotExceeded(table.Name, rows.Count);
            rows.Add(supported.Select(item => reader.IsDBNull(item.Ordinal) ? null : reader.GetValue(item.Ordinal)).ToList());
        }

        return new SeedTableData(
            table.Name,
            supported.Select(item => item.Column).ToList(),
            rows);
    }

    private static string OrderBy(TableDefinition definition, IReadOnlyList<ColumnDefinition> columns)
    {
        var primaryKey = definition.Indexes.FirstOrDefault(index => index.Kind == IndexKind.PrimaryKey);
        var names = primaryKey is null
            ? columns.Where(column => PostgresSeedLiteral.IsSupported(BaseType(column.DataType)))
                .Select(column => column.Name).ToList()
            : primaryKey.KeyColumns.Select(column => column.Name).ToList();
        return names.Count == 0 ? string.Empty : " ORDER BY " + string.Join(", ", names.Select(Quote));
    }

    private static string BaseType(string typeName)
    {
        var parenthesis = typeName.IndexOf('(', StringComparison.Ordinal);
        return (parenthesis < 0 ? typeName : typeName[..parenthesis]).Trim();
    }

    private static string Qualified(ObjectName name)
    {
        return $"{Quote(name.Schema)}.{Quote(name.Name)}";
    }

    private static string Quote(string identifier)
    {
        return $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }
}
