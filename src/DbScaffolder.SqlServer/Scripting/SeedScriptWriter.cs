using System.Text;
using DbScaffolder.Common;
using DbScaffolder.Model;

namespace DbScaffolder.Scripting;

/// <summary>
/// Convierte las filas de una tabla semilla en sentencias <c>INSERT</c> (con <c>IDENTITY_INSERT</c> si hace falta).
/// Función pura: no toca la base.
/// </summary>
internal static class SeedScriptWriter
{
    private const int RowsPerInsert = 500;

    public static SeedScript Write(SeedTableData data, Diagnostics diagnostics)
    {
        if (data.Rows.Count == 0)
        {
            diagnostics.Warning($"Seed table {data.Table} has no rows; no seed script is generated for it.");
            return new SeedScript(data.Table, 0, []);
        }

        var table = data.Table.Quoted;
        var columnList = string.Join(", ", data.Columns.Select(column => ObjectName.Quote(column.Name)));
        var hasIdentity = data.Columns.Any(column => column.IsIdentity);
        var rows = data.Rows
            .Select(row => "    (" + string.Join(", ", row.Select((value, index) => Value(data.Columns[index], value))) + ")")
            .ToList();
        var batch = new StringBuilder();

        if (hasIdentity)
        {
            batch.Append("SET IDENTITY_INSERT ").Append(table).Append(" ON;\n\n");
        }

        for (var start = 0; start < rows.Count; start += RowsPerInsert)
        {
            batch
                .Append("INSERT INTO ").Append(table).Append(" (").Append(columnList).Append(") VALUES\n")
                .Append(string.Join(",\n", rows.Skip(start).Take(RowsPerInsert)))
                .Append(";\n\n");
        }

        if (hasIdentity)
        {
            batch.Append("SET IDENTITY_INSERT ").Append(table).Append(" OFF;");
        }

        return new SeedScript(data.Table, rows.Count, [batch.ToString()]);
    }

    private static string Value(SeedColumn column, object? value)
    {
        return value is null ? "NULL" : SeedLiteral.Format(column.TypeName, value);
    }
}
