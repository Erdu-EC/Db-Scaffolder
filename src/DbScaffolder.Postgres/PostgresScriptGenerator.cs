using System.Text;
using DbScaffolder.Model;
using DbScaffolder.Planning;
using DbScaffolder.Scripting;

namespace DbScaffolder.Postgres;

internal static class PostgresScriptGenerator
{
    public static GenerationResult Generate(
        ScaffoldPlan plan,
        CatalogDetails details,
        DatabaseCatalog catalog,
        IReadOnlyList<SeedScript> seeds)
    {
        var schemaScripts = new List<GeneratedScript>();
        var seedScripts = new List<GeneratedScript>();
        var foreignKeys = PlaceForeignKeys(plan, details);
        var schemas = plan.Ordered.Select(obj => obj.Name.Schema)
            .Where(schema => !string.Equals(schema, "public", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (schemas.Count > 0)
        {
            schemaScripts.Add(new GeneratedScript(
                ScriptLayout.SchemasPath(),
                Build(schemas.Select(schema => $"CREATE SCHEMA IF NOT EXISTS {Quote(schema)};"))));
        }

        for (var index = 0; index < plan.Ordered.Count; index++)
        {
            var obj = plan.Ordered[index];
            var statements = new List<string>();
            switch (obj.Kind)
            {
                case DbObjectKind.Table:
                    statements.AddRange(Table(obj.Name, details.Tables[obj.Id]));
                    break;
                case DbObjectKind.Sequence:
                    statements.Add(Sequence(obj.Name, details.Sequences[obj.Id]));
                    break;
                case DbObjectKind.AliasType:
                    statements.AddRange(Domain(obj.Name, details.AliasTypes[obj.Id]));
                    break;
                case DbObjectKind.View:
                case DbObjectKind.Procedure:
                case DbObjectKind.ScalarFunction:
                case DbObjectKind.Trigger:
                    statements.Add(EnsureTerminated(details.Modules[obj.Id].Definition));
                    if (details.ViewIndexes.TryGetValue(obj.Id, out var viewIndexes))
                    {
                        statements.AddRange(viewIndexes.Select(indexDefinition => CreateIndex(obj.Name, indexDefinition)));
                    }

                    break;
                default:
                    throw new InvalidOperationException($"PostgreSQL cannot generate {obj.Kind} objects.");
            }

            if (foreignKeys.TryGetValue(obj.Id, out var keys))
            {
                statements.AddRange(keys.Select(key => ForeignKey(
                    catalog.Get(key.ParentId).Name,
                    catalog.Get(key.ReferencedId).Name,
                    key)));
            }

            var isRoot = plan.Selection.Get(obj.Id).IsRoot;
            schemaScripts.Add(new GeneratedScript(
                ScriptLayout.ObjectPath(obj, plan.CreationRounds[obj.Id], isRoot),
                Build(statements)));
        }

        var seedDataScripts = seeds.Where(seed => seed.Batches.Count > 0).ToList();
        for (var index = 0; index < seedDataScripts.Count; index++)
        {
            seedScripts.Add(new GeneratedScript(
                ScriptLayout.SeedPath(
                    seedDataScripts[index].Name,
                    plan.SeedRound(seedDataScripts[index].Name)),
                Build(seedDataScripts[index].Batches)));
        }

        return new GenerationResult(schemaScripts, seedScripts);
    }

    private static IEnumerable<string> Table(ObjectName name, TableDefinition table)
    {
        var definitions = table.Columns.Select(Column).ToList();
        definitions.AddRange(table.Indexes
            .Where(index => index.Kind != IndexKind.Index)
            .Select(index => $"CONSTRAINT {Quote(index.Name)} {KeyConstraint(index)}"));
        definitions.AddRange(table.Checks.Select(check =>
            $"CONSTRAINT {Quote(check.Name)} CHECK ({check.Expression})"));

        yield return $"CREATE TABLE {Qualified(name)}\n(\n    {string.Join(",\n    ", definitions)}\n);";
        foreach (var index in table.Indexes.Where(index => index.Kind == IndexKind.Index))
        {
            yield return CreateIndex(name, index);
        }
    }

    private static string Column(ColumnDefinition column)
    {
        var result = new StringBuilder(Quote(column.Name));
        if (column.Computed is { } computed)
        {
            result.Append(' ').Append(column.DataType)
                .Append(" GENERATED ALWAYS AS (").Append(computed.Expression).Append(") STORED");
            if (!column.IsNullable)
            {
                result.Append(" NOT NULL");
            }

            return result.ToString();
        }

        result.Append(' ').Append(column.DataType);
        if (column.Collation is not null)
        {
            result.Append(" COLLATE ").Append(column.Collation);
        }

        if (column.Identity is not null)
        {
            result.Append(" GENERATED BY DEFAULT AS IDENTITY");
        }
        else if (column.Default is { } defaultValue)
        {
            result.Append(" DEFAULT ").Append(defaultValue.Expression);
        }

        if (!column.IsNullable)
        {
            result.Append(" NOT NULL");
        }

        return result.ToString();
    }

    private static string KeyConstraint(IndexDefinition index)
    {
        var keyword = index.Kind == IndexKind.PrimaryKey ? "PRIMARY KEY" : "UNIQUE";
        return $"{keyword} ({KeyColumns(index.KeyColumns)})";
    }

    private static string CreateIndex(ObjectName table, IndexDefinition index)
    {
        var statement = new StringBuilder("CREATE ");
        if (index.IsUnique)
        {
            statement.Append("UNIQUE ");
        }

        statement.Append("INDEX ").Append(Quote(index.Name))
            .Append(" ON ").Append(Qualified(table)).Append(" USING btree (")
            .Append(KeyColumns(index.KeyColumns)).Append(')');
        if (index.IncludedColumns.Count > 0)
        {
            statement.Append(" INCLUDE (").Append(ColumnList(index.IncludedColumns)).Append(')');
        }

        if (index.Filter is not null)
        {
            statement.Append(" WHERE ").Append(index.Filter);
        }

        return statement.Append(';').ToString();
    }

    private static string Sequence(ObjectName name, SequenceDefinition sequence)
    {
        var cache = sequence.CacheSize is { } size ? $"CACHE {size}" : "CACHE";
        return $"CREATE SEQUENCE {Qualified(name)} AS {sequence.DataType}\n"
            + $"    START WITH {sequence.StartValue}\n"
            + $"    INCREMENT BY {sequence.Increment}\n"
            + $"    MINVALUE {sequence.MinimumValue}\n"
            + $"    MAXVALUE {sequence.MaximumValue}\n"
            + $"    {(sequence.IsCycling ? "CYCLE" : "NO CYCLE")}\n"
            + $"    {cache};";
    }

    private static IEnumerable<string> Domain(ObjectName name, AliasTypeDefinition domain)
    {
        if (domain.EnumValues is not null)
        {
            var labels = string.Join(", ", domain.EnumValues.Select(value => Literal(value)));
            yield return $"CREATE TYPE {Qualified(name)} AS ENUM ({labels});";
            yield break;
        }

        yield return $"CREATE DOMAIN {Qualified(name)} AS {domain.BaseType}"
            + (domain.IsNullable ? ";" : " NOT NULL;");

        foreach (var check in domain.Checks ?? [])
        {
            yield return $"ALTER DOMAIN {Qualified(name)} ADD CONSTRAINT {Quote(check.Name)} "
                + $"CHECK ({check.Expression}){(check.IsDisabled ? " NOT VALID" : string.Empty)};";
        }
    }

    private static string ForeignKey(ObjectName parent, ObjectName referenced, ForeignKeyDefinition key)
    {
        var statement = new StringBuilder()
            .Append("ALTER TABLE ").Append(Qualified(parent))
            .Append(" ADD CONSTRAINT ").Append(Quote(key.Name))
            .Append(" FOREIGN KEY (").Append(ColumnList(key.Columns)).Append(')')
            .Append(" REFERENCES ").Append(Qualified(referenced))
            .Append(" (").Append(ColumnList(key.ReferencedColumns)).Append(')');
        if (key.OnDelete != ReferentialAction.NoAction)
        {
            statement.Append(" ON DELETE ").Append(Action(key.OnDelete));
        }

        if (key.OnUpdate != ReferentialAction.NoAction)
        {
            statement.Append(" ON UPDATE ").Append(Action(key.OnUpdate));
        }

        return statement.Append(';').ToString();
    }

    private static Dictionary<DbObjectId, List<ForeignKeyDefinition>> PlaceForeignKeys(
        ScaffoldPlan plan,
        CatalogDetails details)
    {
        var byHost = new Dictionary<DbObjectId, List<ForeignKeyDefinition>>();
        foreach (var table in plan.Ordered.Where(obj => obj.Kind == DbObjectKind.Table))
        {
            foreach (var key in details.Tables[table.Id].ForeignKeys)
            {
                if (plan.HostOf(new ForeignKeyEdge(key.Name, key.ParentId, key.ReferencedId)) is not { } host)
                {
                    continue;
                }

                if (!byHost.TryGetValue(host, out var list))
                {
                    list = [];
                    byHost[host] = list;
                }

                list.Add(key);
            }
        }

        foreach (var list in byHost.Values)
        {
            list.Sort((left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name));
        }

        return byHost;
    }

    private static string Build(IEnumerable<string> statements)
    {
        var builder = new StringBuilder()
            .Append(ScriptBuilder.Marker).Append('\n')
            .Append("-- Do not edit: regenerate with `DbScaffolder extract --manifest <manifest>`.\n\n");
        foreach (var statement in statements)
        {
            builder.Append(ScriptBuilder.Normalize(statement)).Append("\n\n");
        }

        return builder.ToString().TrimEnd('\n') + "\n";
    }

    private static string EnsureTerminated(string statement)
    {
        var normalized = ScriptBuilder.Normalize(statement);
        return normalized.EndsWith(';') ? normalized : normalized + ";";
    }

    private static string KeyColumns(IEnumerable<IndexColumn> columns)
    {
        return string.Join(", ", columns.Select(column =>
            column.IsDescending ? $"{Quote(column.Name)} DESC" : Quote(column.Name)));
    }

    private static string ColumnList(IEnumerable<string> columns)
    {
        return string.Join(", ", columns.Select(Quote));
    }

    private static string Qualified(ObjectName name)
    {
        return $"{Quote(name.Schema)}.{Quote(name.Name)}";
    }

    private static string Quote(string identifier)
    {
        return $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    private static string Literal(string value)
    {
        return "E'" + value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("'", "''", StringComparison.Ordinal) + "'";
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
