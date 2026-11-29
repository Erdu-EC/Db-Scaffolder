using System.Globalization;
using System.Text;
using DbScaffolder.Model;

namespace DbScaffolder.Scripting;

/// <summary>
/// Sentencias DDL de cada tipo de objeto. No incluyen filegroups, particiones, compresión ni fill factor: el
/// destino es una base de pruebas, no una réplica física.
/// </summary>
internal static class DdlWriter
{
    private const string Indent = "    ";

    public static string CreateSchemas(IEnumerable<string> schemas)
    {
        var lines = schemas.Select(schema =>
            $"IF SCHEMA_ID(N'{schema.Replace("'", "''", StringComparison.Ordinal)}') IS NULL\n"
            + $"{Indent}EXEC (N'CREATE SCHEMA {ObjectName.Quote(schema).Replace("'", "''", StringComparison.Ordinal)}');");

        return string.Join("\n", lines);
    }

    /// <summary>
    /// <c>CREATE TABLE</c> con columnas, PK, UNIQUE y CHECK; después los CHECK deshabilitados y los índices. Las
    /// claves foráneas se escriben aparte (<see cref="ForeignKey"/>).
    /// </summary>
    public static IEnumerable<string> Table(ObjectName name, TableDefinition table)
    {
        var lines = table.Columns.Select(column => Column(column, isTableType: false)).ToList();

        foreach (var index in ConstraintIndexes(table))
        {
            lines.Add($"CONSTRAINT {ObjectName.Quote(index.Name)} {KeyConstraint(index)}");
        }

        foreach (var check in SortedChecks(table))
        {
            lines.Add($"CONSTRAINT {ObjectName.Quote(check.Name)} CHECK {check.Expression}");
        }

        yield return $"CREATE TABLE {name.Quoted}\n(\n{Indent}{string.Join($",\n{Indent}", lines)}\n);";

        foreach (var check in SortedChecks(table).Where(check => check.IsDisabled))
        {
            yield return $"ALTER TABLE {name.Quoted} NOCHECK CONSTRAINT {ObjectName.Quote(check.Name)};";
        }

        foreach (var index in table.Indexes
                     .Where(index => index.Kind == IndexKind.Index)
                     .OrderBy(index => index.Name, StringComparer.OrdinalIgnoreCase))
        {
            yield return CreateIndex(name, index);
        }
    }

    /// <summary>
    /// <c>CREATE INDEX</c> de una vista indexada: el clustered primero (SQL Server lo exige antes que los demás).
    /// </summary>
    public static IEnumerable<string> ViewIndexes(ObjectName view, IReadOnlyList<IndexDefinition> indexes)
    {
        return indexes
            .OrderBy(index => index.IsClustered ? 0 : 1)
            .ThenBy(index => index.Name, StringComparer.OrdinalIgnoreCase)
            .Select(index => CreateIndex(view, index));
    }

    public static string TableType(ObjectName name, TableDefinition table)
    {
        var lines = table.Columns.Select(column => Column(column, isTableType: true)).ToList();

        // En un tipo tabla los constraints no admiten nombre: SQL Server se los asigna.
        foreach (var index in ConstraintIndexes(table))
        {
            lines.Add(KeyConstraint(index));
        }

        foreach (var check in SortedChecks(table))
        {
            lines.Add($"CHECK {check.Expression}");
        }

        foreach (var index in table.Indexes
                     .Where(index => index.Kind == IndexKind.Index)
                     .OrderBy(index => index.Name, StringComparer.OrdinalIgnoreCase))
        {
            lines.Add($"INDEX {ObjectName.Quote(index.Name)} {Clustering(index)} ({KeyColumns(index.KeyColumns)})");
        }

        return $"CREATE TYPE {name.Quoted} AS TABLE\n(\n{Indent}{string.Join($",\n{Indent}", lines)}\n);";
    }

    public static IEnumerable<string> ForeignKey(ObjectName parent, ObjectName referenced, ForeignKeyDefinition foreignKey)
    {
        var statement = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"ALTER TABLE {parent.Quoted} WITH {(foreignKey.IsNotTrusted ? "NOCHECK" : "CHECK")} ")
            .Append(CultureInfo.InvariantCulture, $"ADD CONSTRAINT {ObjectName.Quote(foreignKey.Name)} ")
            .Append(CultureInfo.InvariantCulture, $"FOREIGN KEY ({ColumnList(foreignKey.Columns)}) ")
            .Append(CultureInfo.InvariantCulture, $"REFERENCES {referenced.Quoted} ({ColumnList(foreignKey.ReferencedColumns)})");

        if (foreignKey.OnDelete != ReferentialAction.NoAction)
        {
            statement.Append(CultureInfo.InvariantCulture, $" ON DELETE {Action(foreignKey.OnDelete)}");
        }

        if (foreignKey.OnUpdate != ReferentialAction.NoAction)
        {
            statement.Append(CultureInfo.InvariantCulture, $" ON UPDATE {Action(foreignKey.OnUpdate)}");
        }

        if (foreignKey.IsNotForReplication)
        {
            statement.Append(" NOT FOR REPLICATION");
        }

        yield return statement.Append(';').ToString();

        if (foreignKey.IsDisabled)
        {
            yield return $"ALTER TABLE {parent.Quoted} NOCHECK CONSTRAINT {ObjectName.Quote(foreignKey.Name)};";
        }
    }

    public static string Sequence(ObjectName name, SequenceDefinition sequence)
    {
        var cache = sequence.IsCached
            ? sequence.CacheSize is { } size ? $"CACHE {size}" : "CACHE"
            : "NO CACHE";

        return $"CREATE SEQUENCE {name.Quoted}\n"
            + $"{Indent}AS {sequence.DataType}\n"
            + $"{Indent}START WITH {sequence.StartValue}\n"
            + $"{Indent}INCREMENT BY {sequence.Increment}\n"
            + $"{Indent}MINVALUE {sequence.MinimumValue}\n"
            + $"{Indent}MAXVALUE {sequence.MaximumValue}\n"
            + $"{Indent}{(sequence.IsCycling ? "CYCLE" : "NO CYCLE")}\n"
            + $"{Indent}{cache};";
    }

    public static string AliasType(ObjectName name, AliasTypeDefinition alias)
    {
        return $"CREATE TYPE {name.Quoted} FROM {alias.BaseType} {(alias.IsNullable ? "NULL" : "NOT NULL")};";
    }

    public static string DisableTrigger(ObjectName trigger, ObjectName parent)
    {
        return $"DISABLE TRIGGER {trigger.Quoted} ON {parent.Quoted};";
    }

    private static string Column(ColumnDefinition column, bool isTableType)
    {
        var text = new StringBuilder(ObjectName.Quote(column.Name));

        if (column.Computed is { } computed)
        {
            text.Append(CultureInfo.InvariantCulture, $" AS {computed.Expression}");

            if (computed.IsPersisted)
            {
                text.Append(" PERSISTED");

                if (!column.IsNullable)
                {
                    text.Append(" NOT NULL");
                }
            }

            return text.ToString();
        }

        text.Append(' ').Append(column.DataType);

        if (column.Collation is not null)
        {
            text.Append(CultureInfo.InvariantCulture, $" COLLATE {column.Collation}");
        }

        if (column.IsSparse)
        {
            text.Append(" SPARSE");
        }

        if (column.Identity is { } identity)
        {
            text.Append(CultureInfo.InvariantCulture, $" IDENTITY({identity.Seed},{identity.Increment})");
        }

        if (column.IsRowGuid)
        {
            text.Append(" ROWGUIDCOL");
        }

        text.Append(column.IsNullable ? " NULL" : " NOT NULL");

        if (column.Default is { } defaultValue)
        {
            text.Append(isTableType
                ? $" DEFAULT {defaultValue.Expression}"
                : $" CONSTRAINT {ObjectName.Quote(defaultValue.Name)} DEFAULT {defaultValue.Expression}");
        }

        return text.ToString();
    }

    private static IEnumerable<IndexDefinition> ConstraintIndexes(TableDefinition table)
    {
        return table.Indexes
            .Where(index => index.Kind != IndexKind.Index)
            .OrderBy(index => index.Kind)
            .ThenBy(index => index.Name, StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<CheckDefinition> SortedChecks(TableDefinition table)
    {
        return table.Checks.OrderBy(check => check.Name, StringComparer.OrdinalIgnoreCase);
    }

    private static string KeyConstraint(IndexDefinition index)
    {
        var keyword = index.Kind == IndexKind.PrimaryKey ? "PRIMARY KEY" : "UNIQUE";
        var text = $"{keyword} {Clustering(index)} ({KeyColumns(index.KeyColumns)})";
        return index.IgnoreDuplicateKey ? $"{text} WITH (IGNORE_DUP_KEY = ON)" : text;
    }

    private static string CreateIndex(ObjectName table, IndexDefinition index)
    {
        var name = ObjectName.Quote(index.Name);

        switch (index.Type)
        {
            case IndexType.ClusteredColumnstore:
                return $"CREATE CLUSTERED COLUMNSTORE INDEX {name} ON {table.Quoted};";
            case IndexType.NonclusteredColumnstore:
                var columns = ColumnList(index.KeyColumns.Select(column => column.Name));
                var where = index.Filter is null ? "" : $" WHERE {index.Filter}";
                return $"CREATE NONCLUSTERED COLUMNSTORE INDEX {name} ON {table.Quoted} ({columns}){where};";
        }

        var text = new StringBuilder("CREATE ");

        if (index.IsUnique)
        {
            text.Append("UNIQUE ");
        }

        text.Append(CultureInfo.InvariantCulture, $"{Clustering(index)} INDEX {name} ON {table.Quoted} ({KeyColumns(index.KeyColumns)})");

        if (index.IncludedColumns.Count > 0)
        {
            text.Append(CultureInfo.InvariantCulture, $" INCLUDE ({ColumnList(index.IncludedColumns)})");
        }

        if (index.Filter is not null)
        {
            text.Append(CultureInfo.InvariantCulture, $" WHERE {index.Filter}");
        }

        if (index.IgnoreDuplicateKey)
        {
            text.Append(" WITH (IGNORE_DUP_KEY = ON)");
        }

        return text.Append(';').ToString();
    }

    private static string Clustering(IndexDefinition index)
    {
        return index.IsClustered ? "CLUSTERED" : "NONCLUSTERED";
    }

    private static string KeyColumns(IEnumerable<IndexColumn> columns)
    {
        return string.Join(", ", columns.Select(column =>
            column.IsDescending ? $"{ObjectName.Quote(column.Name)} DESC" : ObjectName.Quote(column.Name)));
    }

    private static string ColumnList(IEnumerable<string> columns)
    {
        return string.Join(", ", columns.Select(ObjectName.Quote));
    }

    private static string Action(ReferentialAction action)
    {
        return action switch
        {
            ReferentialAction.Cascade => "CASCADE",
            ReferentialAction.SetNull => "SET NULL",
            ReferentialAction.SetDefault => "SET DEFAULT",
            _ => "NO ACTION"
        };
    }
}
