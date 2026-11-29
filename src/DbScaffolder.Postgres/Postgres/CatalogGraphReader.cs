using DbScaffolder.Model;
using Npgsql;

namespace DbScaffolder.Postgres;

internal sealed class CatalogGraphReader(NpgsqlConnection connection)
{
    private readonly NpgsqlConnection _connection = connection;

    public async Task<DatabaseCatalog> ReadAsync(CancellationToken cancellationToken)
    {
        var database = await PostgresCommandRunner.ReadAsync(_connection,
            "SELECT current_database(), COALESCE(datcollate, '') FROM pg_database WHERE datname = current_database()",
            reader => (Name: reader.GetString(0), Collation: reader.GetString(1)),
            cancellationToken);
        var objects = await PostgresCommandRunner.ReadAsync(_connection,
            """
            SELECT c.oid::int, n.nspname, c.relname,
                   CASE c.relkind WHEN 'r' THEN 'U' WHEN 'p' THEN 'U'
                     WHEN 'v' THEN 'V' WHEN 'm' THEN 'V' WHEN 'S' THEN 'SO' END,
                   0
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relkind IN ('r', 'p', 'v', 'm', 'S')
              AND n.nspname NOT IN ('pg_catalog', 'information_schema')
              AND n.nspname NOT LIKE 'pg_toast%'
            UNION ALL
            SELECT p.oid::int, n.nspname, p.proname,
                   CASE p.prokind WHEN 'p' THEN 'P' ELSE 'FN' END, 0
            FROM pg_proc p
            JOIN pg_namespace n ON n.oid = p.pronamespace
            WHERE p.prokind IN ('f', 'p')
              AND n.nspname NOT IN ('pg_catalog', 'information_schema')
            UNION ALL
            SELECT t.oid::int, n.nspname, t.tgname, 'TR', t.tgrelid::int
            FROM pg_trigger t
            JOIN pg_class c ON c.oid = t.tgrelid
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE NOT t.tgisinternal
              AND n.nspname NOT IN ('pg_catalog', 'information_schema')
            """,
            reader => new ObjectRow(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetInt32(4)),
            cancellationToken);
        var types = await PostgresCommandRunner.ReadAsync(_connection,
            """
            SELECT t.oid::int, n.nspname, t.typname, false, false, NULL::int
            FROM pg_type t
            JOIN pg_namespace n ON n.oid = t.typnamespace
            WHERE t.typtype IN ('d', 'e')
              AND n.nspname NOT IN ('pg_catalog', 'information_schema')
            """,
            reader => new TypeRow(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetBoolean(3),
                reader.GetBoolean(4),
                reader.IsDBNull(5) ? null : reader.GetInt32(5)),
            cancellationToken);
        var typeUsages = await PostgresCommandRunner.ReadAsync(_connection,
            """
            SELECT a.attrelid::int, a.atttypid::int
            FROM pg_attribute a
            JOIN pg_type t ON t.oid = a.atttypid
            WHERE t.typtype IN ('d', 'e') AND a.attnum > 0 AND NOT a.attisdropped
            UNION
            SELECT p.oid::int, p.prorettype::int
            FROM pg_proc p JOIN pg_type t ON t.oid = p.prorettype
            WHERE t.typtype IN ('d', 'e')
            UNION
            SELECT p.oid::int, arg.type_oid::int
            FROM pg_proc p
            CROSS JOIN LATERAL unnest(p.proargtypes) AS arg(type_oid)
            JOIN pg_type t ON t.oid = arg.type_oid
            WHERE t.typtype IN ('d', 'e')
            UNION
            SELECT t.oid::int, t.typbasetype::int
            FROM pg_type t
            WHERE t.typtype = 'd' AND t.typbasetype <> 0
            """,
            reader => new TypeUsageRow(reader.GetInt32(0), reader.GetInt32(1)),
            cancellationToken);
        var dependencies = await PostgresCommandRunner.ReadAsync(_connection,
            """
            WITH refs(source_id, target_id) AS (
                SELECT r.ev_class, d.refobjid
                FROM pg_depend d
                JOIN pg_rewrite r ON d.classid = 'pg_rewrite'::regclass AND r.oid = d.objid
                WHERE d.refclassid IN ('pg_class'::regclass, 'pg_proc'::regclass)
                UNION ALL
                SELECT d.objid, d.refobjid FROM pg_depend d
                WHERE d.classid IN ('pg_class'::regclass, 'pg_proc'::regclass, 'pg_trigger'::regclass)
                  AND d.refclassid IN ('pg_class'::regclass, 'pg_proc'::regclass)
            ), target_objects(oid, schema_name, object_name) AS (
                SELECT c.oid, n.nspname, c.relname
                FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                UNION ALL
                SELECT p.oid, n.nspname, p.proname
                FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
            )
            SELECT refs.source_id::int, refs.target_id::int, target_objects.schema_name, target_objects.object_name
            FROM refs JOIN target_objects ON target_objects.oid = refs.target_id
            WHERE refs.source_id <> refs.target_id
            """,
            reader => new DependencyRow(
                reader.GetInt32(0),
                DbObjectClass.Object,
                reader.GetInt32(1),
                reader.GetString(2),
                reader.GetString(3),
                null,
                null),
            cancellationToken);
        var foreignKeys = await PostgresCommandRunner.ReadAsync(_connection,
            """
            SELECT conname, conrelid::int, confrelid::int
            FROM pg_constraint
            WHERE contype = 'f'
            """,
            reader => new ForeignKeyRow(reader.GetString(0), reader.GetInt32(1), reader.GetInt32(2)),
            cancellationToken);

        return DatabaseCatalog.Create(
            database[0].Name,
            database[0].Collation,
            objects,
            types,
            dependencies,
            typeUsages,
            foreignKeys,
            "public");
    }
}
