using System.Globalization;
using DbScaffolder.Common;
using DbScaffolder.Model;
using DbScaffolder.Scripting;
using Microsoft.Data.SqlClient;

namespace DbScaffolder.SqlServer;

/// <summary>
/// Lee los datos de las tablas semilla sobre la conexión de <see cref="ReferenceDatabase"/>. Solo ejecuta <c>SELECT</c>; armar los <c>INSERT</c> es de
/// <see cref="SeedScriptWriter"/>.
/// </summary>
internal sealed class SeedReader
{
    private readonly SqlConnection _connection;

    public SeedReader(SqlConnection connection)
    {
        _connection = connection;
    }

    public async Task<long> CountAsync(ObjectName table, CancellationToken cancellationToken)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = $"SELECT COUNT_BIG(*) FROM {table.Quoted}";
        command.CommandTimeout = SqlCommandRunner.CommandTimeoutSeconds;
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    public async Task<SeedTableData> ReadAsync(
        DbObject table,
        TableDefinition definition,
        Diagnostics diagnostics,
        CancellationToken cancellationToken)
    {
        // Calculadas y rowversion las genera el servidor.
        var columns = definition
            .Columns
            .Where(column => column.Computed is null && !IsRowVersion(column))
            .ToList();

        await using var command = _connection.CreateCommand();
        command.CommandText =
            $"SELECT {string.Join(", ", columns.Select(column => ObjectName.Quote(column.Name)))} "
            + $"FROM {table.Name.Quoted}{OrderBy(definition, columns)}";
        command.CommandTimeout = SqlCommandRunner.CommandTimeoutSeconds;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var included = new List<(SeedColumn Column, int Ordinal)>();

        for (var ordinal = 0; ordinal < columns.Count; ordinal++)
        {
            var type = reader.GetDataTypeName(ordinal).ToLowerInvariant();

            if (SeedLiteral.IsSupported(type))
            {
                included.Add((new SeedColumn(columns[ordinal].Name, type, columns[ordinal].Identity is not null), ordinal));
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
            rows.Add(included.Select(item => Value(reader, item.Ordinal, item.Column.TypeName)).ToList());
        }

        return new SeedTableData(table.Name, included.Select(item => item.Column).ToList(), rows);
    }

    private static object? Value(SqlDataReader reader, int ordinal, string type)
    {
        if (reader.IsDBNull(ordinal))
        {
            return null;
        }

        // GetValue lanza OverflowException con decimales de más de 28 dígitos; SqlDecimal los admite todos.
        return type is "decimal" or "numeric" ? reader.GetSqlDecimal(ordinal) : reader.GetValue(ordinal);
    }

    /// <summary>
    /// Orden estable para que <c>check</c> no vea diferencias: la clave primaria, o todas las columnas ordenables.
    /// </summary>
    private static string OrderBy(TableDefinition definition, IReadOnlyList<ColumnDefinition> columns)
    {
        var primaryKey = definition.Indexes.FirstOrDefault(index => index.Kind == IndexKind.PrimaryKey);

        var names = primaryKey is not null
            ? primaryKey.KeyColumns.Select(column => column.Name).ToList()
            : columns
                .Where(column => SeedLiteral.IsOrderable(BaseType(column)))
                .Select(column => column.Name)
                .ToList();

        return names.Count == 0
            ? string.Empty
            : " ORDER BY " + string.Join(", ", names.Select(ObjectName.Quote));
    }

    private static bool IsRowVersion(ColumnDefinition column)
    {
        return BaseType(column) is "timestamp" or "rowversion";
    }

    /// <summary>
    /// <c>varchar(100)</c> → <c>varchar</c>. Los tipos definidos por el usuario quedan como <c>[esquema].[tipo]</c>.
    /// </summary>
    private static string BaseType(ColumnDefinition column)
    {
        var type = column.DataType;
        var parenthesis = type.IndexOf('(', StringComparison.Ordinal);
        return (parenthesis < 0 ? type : type[..parenthesis]).Trim().ToLower(CultureInfo.InvariantCulture);
    }
}
