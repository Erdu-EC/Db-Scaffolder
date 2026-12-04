using DbScaffolder.Common;
using DbScaffolder.Model;
using Npgsql;

namespace DbScaffolder.Postgres;

internal sealed class DefinitionReader(NpgsqlConnection connection)
{
    private readonly NpgsqlConnection _connection = connection;

    public async Task<CatalogDetails> ReadAsync(
        IReadOnlyList<DbObject> objects,
        Diagnostics diagnostics,
        CancellationToken cancellationToken)
    {
        var details = new CatalogDetails();
        var tableOwners = objects.Where(obj => obj.Kind == DbObjectKind.Table).ToDictionary(obj => obj.Id.Value);
        var ids = objects.Select(obj => obj.Id.Value).ToArray();

        if (tableOwners.Count > 0)
        {
            var columns = await ReadColumnsAsync(tableOwners.Keys, cancellationToken);
            var checks = await ReadChecksAsync(tableOwners.Keys, cancellationToken);
            var indexes = await ReadIndexesAsync(tableOwners.Keys, diagnostics, cancellationToken);
            var foreignKeys = await ReadForeignKeyColumnsAsync(tableOwners.Keys, cancellationToken);

            foreach (var (id, table) in tableOwners)
            {
                details.Tables[table.Id] = new TableDefinition(
                    columns.Where(column => column.ObjectId == id).Select(column => column.Definition).ToList(),
                    indexes.Where(index => index.ObjectId == id).Select(index => index.Definition).ToList(),
                    checks.Where(check => check.ObjectId == id).Select(check => check.Definition).ToList(),
                    BuildForeignKeys(id, foreignKeys));
            }
        }

        var viewIds = objects.Where(obj => obj.Kind == DbObjectKind.View).Select(obj => obj.Id.Value).ToArray();
        if (viewIds.Length > 0)
        {
            var viewIndexes = await ReadIndexesAsync(viewIds, diagnostics, cancellationToken);
            foreach (var group in viewIndexes.GroupBy(index => index.ObjectId))
            {
                details.ViewIndexes[DbObjectId.Object(group.Key)] = group.Select(index => index.Definition).ToList();
            }
        }

        await ReadModulesAsync(objects.Where(obj => obj.IsModule).ToList(), details, cancellationToken);
        await ReadSequencesAsync(objects.Where(obj => obj.Kind == DbObjectKind.Sequence).ToList(), details,
            cancellationToken);
        await ReadUserTypesAsync(
            objects.Where(obj => obj.Kind == DbObjectKind.AliasType).ToList(),
            details,
            cancellationToken);
        return details;
    }

    private async Task<List<(int ObjectId, ColumnDefinition Definition)>> ReadColumnsAsync(
        IEnumerable<int> ids,
        CancellationToken cancellationToken)
    {
        return await PostgresCommandRunner.ReadAsync(_connection,
            """
            SELECT a.attrelid::int, a.attname, format_type(a.atttypid, a.atttypmod),
                   CASE WHEN a.attcollation <> t.typcollation
                        THEN quote_ident(cn.nspname) || '.' || quote_ident(co.collname) END,
                   NOT a.attnotnull, a.attidentity::text, a.attgenerated::text,
                   CASE WHEN a.attgenerated <> '' THEN pg_get_expr(ad.adbin, ad.adrelid) END,
                   CASE WHEN a.attgenerated = '' THEN pg_get_expr(ad.adbin, ad.adrelid) END
            FROM pg_attribute a
            JOIN pg_class c ON c.oid = a.attrelid
            JOIN pg_type t ON t.oid = a.atttypid
            LEFT JOIN pg_collation co ON co.oid = a.attcollation
            LEFT JOIN pg_namespace cn ON cn.oid = co.collnamespace
            LEFT JOIN pg_attrdef ad ON ad.adrelid = a.attrelid AND ad.adnum = a.attnum
            WHERE a.attrelid::int = ANY(@ids) AND a.attnum > 0 AND NOT a.attisdropped
            ORDER BY a.attrelid, a.attnum
            """,
            reader =>
            {
                var generated = reader.GetString(6);
                var identity = reader.GetString(5);
                var computed = generated.Length == 0 ? null : new ComputedDefinition(reader.GetString(7), true);
                var defaultExpression = reader.IsDBNull(8) ? null : reader.GetString(8);
                return (
                    reader.GetInt32(0),
                    new ColumnDefinition(
                        reader.GetString(1),
                        reader.GetString(2),
                        reader.IsDBNull(3) ? null : reader.GetString(3),
                        reader.GetBoolean(4),
                        identity.Length == 0 ? null : new IdentityDefinition("1", "1"),
                        computed,
                        Default: defaultExpression is null
                            ? null
                            : new DefaultDefinition(string.Empty, defaultExpression)));
            },
            cancellationToken,
            ("ids", ids.ToArray()));
    }

    private async Task<List<(int ObjectId, CheckDefinition Definition)>> ReadChecksAsync(
        IEnumerable<int> ids,
        CancellationToken cancellationToken)
    {
        return await PostgresCommandRunner.ReadAsync(_connection,
            """
            SELECT conrelid::int, conname, pg_get_expr(conbin, conrelid)
            FROM pg_constraint
            WHERE contype = 'c' AND conrelid::int = ANY(@ids)
            ORDER BY conrelid, conname
            """,
            reader => (reader.GetInt32(0), new CheckDefinition(reader.GetString(1), reader.GetString(2))),
            cancellationToken,
            ("ids", ids.ToArray()));
    }

    private async Task<List<(int ObjectId, IndexDefinition Definition)>> ReadIndexesAsync(
        IEnumerable<int> ids,
        Diagnostics diagnostics,
        CancellationToken cancellationToken)
    {
        var rows = await PostgresCommandRunner.ReadAsync(_connection,
            """
            SELECT i.indrelid::int, i.indexrelid::int, ci.relname, i.indisunique, i.indisprimary,
                   con.contype::text, k.ordinality::int, a.attname, i.indnkeyatts::int,
                   pg_get_expr(i.indpred, i.indrelid), am.amname
            FROM pg_index i
            JOIN pg_class ci ON ci.oid = i.indexrelid
            JOIN pg_am am ON am.oid = ci.relam
            LEFT JOIN pg_constraint con ON con.conindid = i.indexrelid
            JOIN LATERAL unnest(i.indkey) WITH ORDINALITY AS k(attnum, ordinality) ON true
            LEFT JOIN pg_attribute a ON a.attrelid = i.indrelid AND a.attnum = k.attnum
            WHERE i.indrelid::int = ANY(@ids)
            ORDER BY i.indrelid, i.indexrelid, k.ordinality
            """,
            reader => new
            {
                ObjectId = reader.GetInt32(0),
                IndexId = reader.GetInt32(1),
                Name = reader.GetString(2),
                IsUnique = reader.GetBoolean(3),
                IsPrimary = reader.GetBoolean(4),
                ConstraintType = reader.IsDBNull(5) ? null : reader.GetString(5),
                Position = reader.GetInt32(6),
                Column = reader.IsDBNull(7) ? null : reader.GetString(7),
                KeyCount = reader.GetInt32(8),
                Filter = reader.IsDBNull(9) ? null : reader.GetString(9),
                AccessMethod = reader.GetString(10)
            },
            cancellationToken,
            ("ids", ids.ToArray()));
        var result = new List<(int ObjectId, IndexDefinition Definition)>();

        foreach (var indexRows in rows.GroupBy(row => row.IndexId))
        {
            var first = indexRows.First();
            var keys = indexRows.Where(row => row.Position <= row.KeyCount).ToList();
            if (keys.Any(row => row.Column is null))
            {
                diagnostics.Warning($"Index {first.Name} contains expression columns and is skipped.");
                continue;
            }

            var kind = first.IsPrimary
                ? IndexKind.PrimaryKey
                : first.ConstraintType == "u"
                    ? IndexKind.UniqueConstraint
                    : IndexKind.Index;
            var definition = new IndexDefinition(
                first.Name,
                kind,
                IndexType.Nonclustered,
                first.IsUnique,
                keys.Select(row => new IndexColumn(row.Column!)).ToList(),
                indexRows.Where(row => row.Position > row.KeyCount && row.Column is not null)
                    .Select(row => row.Column!).ToList(),
                first.Filter);
            result.Add((first.ObjectId, definition));
        }

        return result;
    }

    private async Task<List<ForeignKeyColumn>> ReadForeignKeyColumnsAsync(
        IEnumerable<int> ids,
        CancellationToken cancellationToken)
    {
        return await PostgresCommandRunner.ReadAsync(_connection,
            """
            SELECT con.oid::int, con.conrelid::int, con.conname, con.confrelid::int,
                   CASE con.confdeltype WHEN 'c' THEN 1 WHEN 'n' THEN 2 WHEN 'd' THEN 3 ELSE 0 END,
                   CASE con.confupdtype WHEN 'c' THEN 1 WHEN 'n' THEN 2 WHEN 'd' THEN 3 ELSE 0 END,
                   pa.attname, ra.attname, k.ordinality::int
            FROM pg_constraint con
            JOIN LATERAL unnest(con.conkey, con.confkey) WITH ORDINALITY AS k(parent_attnum, ref_attnum, ordinality) ON true
            JOIN pg_attribute pa ON pa.attrelid = con.conrelid AND pa.attnum = k.parent_attnum
            JOIN pg_attribute ra ON ra.attrelid = con.confrelid AND ra.attnum = k.ref_attnum
            WHERE con.contype = 'f' AND con.conrelid::int = ANY(@ids)
            ORDER BY con.oid, k.ordinality
            """,
            reader => new ForeignKeyColumn(
                reader.GetInt32(0),
                reader.GetInt32(1),
                reader.GetString(2),
                reader.GetInt32(3),
                (ReferentialAction)reader.GetInt32(4),
                (ReferentialAction)reader.GetInt32(5),
                reader.GetString(6),
                reader.GetString(7)),
            cancellationToken,
            ("ids", ids.ToArray()));
    }

    private async Task ReadModulesAsync(
        List<DbObject> objects,
        CatalogDetails details,
        CancellationToken cancellationToken)
    {
        if (objects.Count == 0)
        {
            return;
        }

        var ids = objects.Select(obj => obj.Id.Value).ToArray();
        var definitions = await PostgresCommandRunner.ReadAsync(_connection,
            """
            SELECT p.oid::int, pg_get_functiondef(p.oid)
            FROM pg_proc p WHERE p.oid::int = ANY(@ids)
            UNION ALL
            SELECT c.oid::int,
                   CASE WHEN c.relkind = 'm' THEN 'CREATE MATERIALIZED VIEW ' ELSE 'CREATE OR REPLACE VIEW ' END
                   || quote_ident(n.nspname) || '.' || quote_ident(c.relname) || ' AS '
                   || pg_get_viewdef(c.oid, true) || ';'
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.oid::int = ANY(@ids) AND c.relkind IN ('v', 'm')
            UNION ALL
            SELECT t.oid::int, pg_get_triggerdef(t.oid, true) || ';'
            FROM pg_trigger t WHERE t.oid::int = ANY(@ids) AND NOT t.tgisinternal
            """,
            reader => (Id: reader.GetInt32(0), Definition: reader.GetString(1)),
            cancellationToken,
            ("ids", ids));

        var byId = definitions.ToDictionary(row => row.Id, row => row.Definition);
        foreach (var obj in objects)
        {
            if (byId.TryGetValue(obj.Id.Value, out var definition))
            {
                details.Modules[obj.Id] = new ModuleDefinition(definition);
            }
        }
    }

    private async Task ReadSequencesAsync(
        List<DbObject> objects,
        CatalogDetails details,
        CancellationToken cancellationToken)
    {
        if (objects.Count == 0)
        {
            return;
        }

        var sequences = await PostgresCommandRunner.ReadAsync(_connection,
            """
            SELECT c.oid::int, format_type(s.seqtypid, NULL), s.seqstart::text, s.seqincrement::text,
                   s.seqmin::text, s.seqmax::text, s.seqcycle, s.seqcache
            FROM pg_sequence s JOIN pg_class c ON c.oid = s.seqrelid
            WHERE c.oid::int = ANY(@ids)
            """,
            reader => (
                Id: reader.GetInt32(0),
                Definition: new SequenceDefinition(
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    reader.GetBoolean(6),
                    true,
                    reader.GetInt32(7))),
            cancellationToken,
            ("ids", objects.Select(obj => obj.Id.Value).ToArray()));

        foreach (var sequence in sequences)
        {
            details.Sequences[DbObjectId.Object(sequence.Id)] = sequence.Definition;
        }
    }

    private async Task ReadUserTypesAsync(
        List<DbObject> objects,
        CatalogDetails details,
        CancellationToken cancellationToken)
    {
        if (objects.Count == 0)
        {
            return;
        }

        var typeIds = objects.Select(obj => obj.Id.Value).ToArray();
        var typeRows = await PostgresCommandRunner.ReadAsync(_connection,
            """
            SELECT t.oid::int, t.typtype,
                   CASE WHEN t.typtype = 'd' THEN format_type(t.typbasetype, t.typtypmod) ELSE '' END,
                   CASE WHEN t.typtype = 'd' THEN NOT t.typnotnull ELSE true END,
                   COALESCE(array_agg(e.enumlabel ORDER BY e.enumsortorder)
                       FILTER (WHERE e.enumlabel IS NOT NULL), ARRAY[]::text[])
            FROM pg_type t
            LEFT JOIN pg_enum e ON e.enumtypid = t.oid
            WHERE t.oid::int = ANY(@ids)
            GROUP BY t.oid, t.typtype, t.typbasetype, t.typtypmod, t.typnotnull
            """,
            reader => (
                Id: reader.GetInt32(0),
                Kind: reader.GetChar(1),
                BaseType: reader.GetString(2),
                IsNullable: reader.GetBoolean(3),
                EnumValues: reader.GetFieldValue<string[]>(4)),
            cancellationToken,
            ("ids", typeIds));
        var checkRows = await PostgresCommandRunner.ReadAsync(_connection,
            """
            SELECT contypid::int, conname, pg_get_expr(conbin, 0), NOT convalidated
            FROM pg_constraint
            WHERE contypid::int = ANY(@ids)
            ORDER BY contypid, conname
            """,
            reader => (
                TypeId: reader.GetInt32(0),
                Definition: new CheckDefinition(reader.GetString(1), reader.GetString(2), reader.GetBoolean(3))),
            cancellationToken,
            ("ids", typeIds));
        var checksByType = checkRows.ToLookup(row => row.TypeId, row => row.Definition);

        foreach (var type in typeRows)
        {
            details.AliasTypes[DbObjectId.Type(type.Id)] = new AliasTypeDefinition(
                type.BaseType,
                type.IsNullable,
                [.. checksByType[type.Id]],
                type.Kind == 'e' ? type.EnumValues : null);
        }
    }

    private static List<ForeignKeyDefinition> BuildForeignKeys(int objectId, IEnumerable<ForeignKeyColumn> rows)
    {
        return rows.Where(row => row.ObjectId == objectId)
            .GroupBy(row => row.ConstraintId)
            .Select(group =>
            {
                var first = group.First();
                return new ForeignKeyDefinition(
                    first.Name,
                    DbObjectId.Object(first.ObjectId),
                    DbObjectId.Object(first.ReferencedObjectId),
                    group.Select(row => row.Column).ToList(),
                    group.Select(row => row.ReferencedColumn).ToList(),
                    first.OnDelete,
                    first.OnUpdate);
            })
            .ToList();
    }

    private sealed record ForeignKeyColumn(
        int ConstraintId,
        int ObjectId,
        string Name,
        int ReferencedObjectId,
        ReferentialAction OnDelete,
        ReferentialAction OnUpdate,
        string Column,
        string ReferencedColumn);
}