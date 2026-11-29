using System.Globalization;
using System.Text;
using DbScaffolder.Common;
using DbScaffolder.Model;
using DbScaffolder.Scripting;

namespace DbScaffolder.Postgres;

internal static class PostgresSeedScriptWriter
{
    private const int RowsPerInsert = 500;

    public static SeedScript Write(SeedTableData data, Diagnostics diagnostics)
    {
        if (data.Rows.Count == 0)
        {
            diagnostics.Warning($"Seed table {data.Table} has no rows; no seed script is generated for it.");
            return new SeedScript(data.Table, 0, []);
        }

        var table = Qualified(data.Table);
        var columns = string.Join(", ", data.Columns.Select(column => Quote(column.Name)));
        var identity = data.Columns.Any(column => column.IsIdentity) ? " OVERRIDING SYSTEM VALUE" : string.Empty;
        if (data.Columns.Count == 0)
        {
            var defaults = Enumerable.Repeat($"INSERT INTO {table} DEFAULT VALUES;", data.Rows.Count);
            return new SeedScript(data.Table, data.Rows.Count, [string.Join("\n", defaults)]);
        }

        var values = data.Rows
            .Select(row => "    (" + string.Join(", ", row.Select((value, index) => Value(data.Columns[index], value))) + ")")
            .ToList();
        var batch = new StringBuilder();

        for (var start = 0; start < values.Count; start += RowsPerInsert)
        {
            batch.Append("INSERT INTO ").Append(table).Append(" (").Append(columns).Append(')')
                .Append(identity).Append(" VALUES\n")
                .Append(string.Join(",\n", values.Skip(start).Take(RowsPerInsert))).Append(";\n\n");
        }

        return new SeedScript(data.Table, values.Count, [batch.ToString().TrimEnd()]);
    }

    private static string Value(SeedColumn column, object? value)
    {
        return value is null ? "NULL" : PostgresSeedLiteral.Format(column.TypeName, value);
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

internal static class PostgresSeedLiteral
{
    private static readonly HashSet<string> SupportedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "bool", "boolean", "int2", "smallint", "int4", "integer", "int8", "bigint",
        "numeric", "decimal", "float4", "real", "float8", "double precision",
        "char", "character", "bpchar", "varchar", "character varying", "text", "name",
        "uuid", "date", "timestamp", "timestamp without time zone", "timestamptz", "timestamp with time zone",
        "time", "time without time zone", "timetz", "time with time zone", "bytea"
    };

    public static bool IsSupported(string typeName)
    {
        return SupportedTypes.Contains(typeName);
    }

    public static string Format(string typeName, object value)
    {
        var invariant = CultureInfo.InvariantCulture;
        return typeName.ToLowerInvariant() switch
        {
            "bool" or "boolean" => (bool)value ? "TRUE" : "FALSE",
            "int2" or "smallint" or "int4" or "integer" or "int8" or "bigint"
                => Convert.ToString(value, invariant)!,
            "numeric" or "decimal" or "float4" or "real" or "float8" or "double precision"
                => Convert.ToString(value, invariant)!,
            "char" or "character" or "bpchar" or "varchar" or "character varying" or "text" or "name"
                => Text((string)value),
            "uuid" => $"'{(Guid)value:D}'",
            "date" => $"'{((DateTime)value):yyyy-MM-dd}'",
            "timestamp" or "timestamp without time zone"
                => $"'{((DateTime)value).ToString("yyyy-MM-dd HH:mm:ss.fffffff", invariant)}'",
            "timestamptz" or "timestamp with time zone"
                => $"'{TimestampWithZone(value, invariant)}'",
            "time" or "time without time zone"
                => $"'{Time(value, invariant)}'",
            "timetz" or "time with time zone"
                => $"'{TimeWithZone(value, invariant)}'",
            "bytea" => $"decode('{Convert.ToHexString((byte[])value)}', 'hex')",
            _ => throw new NotSupportedException($"Seed values of type '{typeName}' are not supported.")
        };
    }

    private static string Text(string value)
    {
        return "E'" + value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("'", "''", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\t", "\\t", StringComparison.Ordinal) + "'";
    }

    private static string TimestampWithZone(object value, CultureInfo invariant)
    {
        return value switch
        {
            DateTimeOffset dateTimeOffset => dateTimeOffset.ToString("yyyy-MM-dd HH:mm:ss.fffffffzzz", invariant),
            DateTime dateTime => dateTime.ToString("yyyy-MM-dd HH:mm:ss.fffffffK", invariant),
            _ => Convert.ToString(value, invariant)!
        };
    }

    private static string Time(object value, CultureInfo invariant)
    {
        return value switch
        {
            TimeSpan time => time.ToString(@"hh\:mm\:ss\.fffffff", invariant),
            DateTime dateTime => dateTime.ToString("HH:mm:ss.fffffff", invariant),
            _ => Convert.ToString(value, invariant)!
        };
    }

    private static string TimeWithZone(object value, CultureInfo invariant)
    {
        return value switch
        {
            DateTimeOffset dateTimeOffset => dateTimeOffset.ToString("HH:mm:ss.fffffffzzz", invariant),
            TimeSpan time => time.ToString(@"hh\:mm\:ss\.fffffff", invariant),
            _ => Convert.ToString(value, invariant)!
        };
    }
}
