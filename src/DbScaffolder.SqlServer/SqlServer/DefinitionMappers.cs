using DbScaffolder.Common;
using DbScaffolder.Model;
using Microsoft.Data.SqlClient;

namespace DbScaffolder.SqlServer;

internal sealed record IndexRow(
    int ObjectId,
    int IndexId,
    string Name,
    byte Type,
    bool IsUnique,
    bool IsPrimaryKey,
    bool IsUniqueConstraint,
    bool IgnoreDuplicateKey,
    string? Filter);

internal sealed record IndexColumnRow(int ObjectId, int IndexId, byte KeyOrdinal, bool IsDescending, bool IsIncluded, string Name);

internal sealed record ForeignKeyColumnRow(
    int ObjectId,
    string Name,
    int ReferencedObjectId,
    ReferentialAction OnDelete,
    ReferentialAction OnUpdate,
    bool IsNotForReplication,
    bool IsDisabled,
    bool IsNotTrusted,
    string Column,
    string ReferencedColumn);

/// <summary>
/// Fila de catálogo a record del modelo. Los lectores solo ejecutan y reparten; el armado de cada definición vive aquí.
/// </summary>
internal static class DefinitionMappers
{
    public static ColumnDefinition ReadColumn(SqlDataReader reader, string defaultCollation)
    {
        var dataType = SqlTypeFormatter.Format(
            reader.GetString(2),
            reader.GetBoolean(3),
            reader.GetNullableString(4),
            reader.GetInt16(5),
            reader.GetByte(6),
            reader.GetByte(7));

        var collation = reader.GetNullableString(9);

        if (string.Equals(collation, defaultCollation, StringComparison.OrdinalIgnoreCase))
        {
            collation = null;
        }

        var seed = reader.GetNullableString(10);
        var identity = seed is null ? null : new IdentityDefinition(seed, reader.GetString(11));

        var computedExpression = reader.GetNullableString(12);
        var computed = computedExpression is null
            ? null
            : new ComputedDefinition(computedExpression, reader.GetBoolean(13));

        var defaultName = reader.GetNullableString(16);
        var defaultDefinition = defaultName is null ? null : new DefaultDefinition(defaultName, reader.GetString(17));

        return new ColumnDefinition(
            reader.GetString(1),
            dataType,
            collation,
            reader.GetBoolean(8),
            identity,
            computed,
            reader.GetBoolean(14),
            reader.GetBoolean(15),
            defaultDefinition);
    }

    public static (int ObjectId, CheckDefinition Check) ReadCheck(SqlDataReader reader)
    {
        return (
            reader.GetInt32(0),
            new CheckDefinition(reader.GetString(1), reader.GetString(2), reader.GetBoolean(3)));
    }

    public static IndexRow ReadIndex(SqlDataReader reader)
    {
        return new IndexRow(
            reader.GetInt32(0),
            reader.GetInt32(1),
            reader.GetString(2),
            reader.GetByte(3),
            reader.GetBoolean(4),
            reader.GetBoolean(5),
            reader.GetBoolean(6),
            reader.GetBoolean(7),
            reader.GetNullableString(8));
    }

    public static IndexColumnRow ReadIndexColumn(SqlDataReader reader)
    {
        return new IndexColumnRow(
            reader.GetInt32(0),
            reader.GetInt32(1),
            reader.GetByte(2),
            reader.GetBooleanOrFalse(3),
            reader.GetBooleanOrFalse(4),
            reader.GetString(5));
    }

    public static ForeignKeyColumnRow ReadForeignKeyColumn(SqlDataReader reader)
    {
        return new ForeignKeyColumnRow(
            reader.GetInt32(0),
            reader.GetString(1),
            reader.GetInt32(2),
            (ReferentialAction)reader.GetByte(3),
            (ReferentialAction)reader.GetByte(4),
            reader.GetBoolean(5),
            reader.GetBoolean(6),
            reader.GetBoolean(7),
            reader.GetString(8),
            reader.GetString(9));
    }

    /// <summary>
    /// Una clave foránea por nombre, con sus columnas en orden (una fila por columna).
    /// </summary>
    public static List<ForeignKeyDefinition> BuildForeignKeys(int objectId, IEnumerable<ForeignKeyColumnRow> rows)
    {
        return rows
            .Where(row => row.ObjectId == objectId)
            .GroupBy(row => row.Name, StringComparer.Ordinal)
            .Select(group =>
            {
                var first = group.First();
                return new ForeignKeyDefinition(
                    first.Name,
                    DbObjectId.Object(objectId),
                    DbObjectId.Object(first.ReferencedObjectId),
                    group.Select(row => row.Column).ToList(),
                    group.Select(row => row.ReferencedColumn).ToList(),
                    first.OnDelete,
                    first.OnUpdate,
                    first.IsNotForReplication,
                    first.IsDisabled,
                    first.IsNotTrusted);
            })
            .ToList();
    }

    /// <summary>
    /// Índices de <paramref name="owner"/> (tabla, tipo tabla o vista). Los de tipo no soportado se omiten con aviso.
    /// </summary>
    public static List<IndexDefinition> BuildIndexes(
        int objectId,
        DbObject owner,
        IEnumerable<IndexRow> indexes,
        ILookup<(int ObjectId, int IndexId), IndexColumnRow> columnsByIndex,
        Diagnostics diagnostics)
    {
        var definitions = new List<IndexDefinition>();

        foreach (var index in indexes.Where(index => index.ObjectId == objectId))
        {
            if (index.Type is not (1 or 2 or 5 or 6))
            {
                diagnostics.Warning(
                    $"Index {index.Name} on {owner.Name} has an unsupported type ({index.Type}); it is skipped.");
                continue;
            }

            var type = (IndexType)index.Type;
            var rows = columnsByIndex[(objectId, index.IndexId)].ToList();
            var isColumnstore = type is IndexType.ClusteredColumnstore or IndexType.NonclusteredColumnstore;

            // En columnstore todas las columnas tienen key_ordinal 0; en rowstore las filas con key_ordinal 0
            // que no son INCLUDE son columnas de partición.
            var keyColumns = isColumnstore
                ? type == IndexType.NonclusteredColumnstore
                    ? rows.Select(row => new IndexColumn(row.Name)).ToList()
                    : []
                : rows.Where(row => row.KeyOrdinal > 0)
                    .Select(row => new IndexColumn(row.Name, row.IsDescending))
                    .ToList();
            var includedColumns = isColumnstore
                ? []
                : rows.Where(row => row.KeyOrdinal == 0 && row.IsIncluded).Select(row => row.Name).ToList();

            var kind = index.IsPrimaryKey
                ? IndexKind.PrimaryKey
                : index.IsUniqueConstraint
                    ? IndexKind.UniqueConstraint
                    : IndexKind.Index;

            definitions.Add(new IndexDefinition(
                index.Name,
                kind,
                type,
                index.IsUnique,
                keyColumns,
                includedColumns,
                index.Filter,
                index.IgnoreDuplicateKey));
        }

        return definitions;
    }

    public static (int ObjectId, string? Definition, bool AnsiNulls, bool QuotedIdentifier, bool IsDisabled) ReadModule(
        SqlDataReader reader)
    {
        return (
            reader.GetInt32(0),
            reader.GetNullableString(1),
            reader.GetBoolean(2),
            reader.GetBoolean(3),
            reader.GetBoolean(4));
    }

    public static (int ObjectId, SequenceDefinition Sequence) ReadSequence(SqlDataReader reader)
    {
        return (
            reader.GetInt32(0),
            new SequenceDefinition(
                SqlTypeFormatter.Format(
                    reader.GetString(1),
                    reader.GetBoolean(2),
                    reader.GetNullableString(3),
                    0,
                    reader.GetByte(4),
                    reader.GetByte(5)),
                reader.GetString(6),
                reader.GetString(7),
                reader.GetString(8),
                reader.GetString(9),
                reader.GetBoolean(10),
                reader.GetBoolean(11),
                reader.GetNullableInt32(12)));
    }

    public static (int UserTypeId, AliasTypeDefinition Alias) ReadAliasType(SqlDataReader reader)
    {
        return (
            reader.GetInt32(0),
            new AliasTypeDefinition(
                SqlTypeFormatter.Format(
                    reader.GetString(1),
                    false,
                    null,
                    reader.GetInt16(2),
                    reader.GetByte(3),
                    reader.GetByte(4)),
                reader.GetBoolean(5)));
    }
}
