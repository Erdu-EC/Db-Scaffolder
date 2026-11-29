namespace DbScaffolder.Model;

// Definiciones completas de los objetos seleccionados, listas para escribir el DDL.

/// <param name="DataType">Tipo ya formateado (<c>varchar(100)</c>, <c>[dbo].[MiTipo]</c>).</param>
/// <param name="Collation">Solo cuando difiere de la collation por defecto de la base.</param>
internal sealed record ColumnDefinition(
    string Name,
    string DataType,
    string? Collation,
    bool IsNullable,
    IdentityDefinition? Identity = null,
    ComputedDefinition? Computed = null,
    bool IsRowGuid = false,
    bool IsSparse = false,
    DefaultDefinition? Default = null
);

internal sealed record IdentityDefinition(string Seed, string Increment);

internal sealed record ComputedDefinition(string Expression, bool IsPersisted);

internal sealed record DefaultDefinition(string Name, string Expression);

internal enum IndexKind
{
    PrimaryKey,
    UniqueConstraint,
    Index
}

/// <summary>
/// Valores de <c>sys.indexes.type</c> que se generan.
/// </summary>
internal enum IndexType
{
    Clustered = 1,
    Nonclustered = 2,
    ClusteredColumnstore = 5,
    NonclusteredColumnstore = 6
}

internal sealed record IndexColumn(string Name, bool IsDescending = false);

internal sealed record IndexDefinition(
    string Name,
    IndexKind Kind,
    IndexType Type,
    bool IsUnique,
    IReadOnlyList<IndexColumn> KeyColumns,
    IReadOnlyList<string> IncludedColumns,
    string? Filter = null,
    bool IgnoreDuplicateKey = false
)
{
    public bool IsClustered
    {
        get
        {
            return Type is IndexType.Clustered or IndexType.ClusteredColumnstore;
        }
    }
}

internal sealed record CheckDefinition(string Name, string Expression, bool IsDisabled = false);

/// <summary>
/// Valores de <c>sys.foreign_keys.delete_referential_action</c> / <c>update_referential_action</c>.
/// </summary>
internal enum ReferentialAction
{
    NoAction = 0,
    Cascade = 1,
    SetNull = 2,
    SetDefault = 3
}

internal sealed record ForeignKeyDefinition(
    string Name,
    DbObjectId ParentId,
    DbObjectId ReferencedId,
    IReadOnlyList<string> Columns,
    IReadOnlyList<string> ReferencedColumns,
    ReferentialAction OnDelete = ReferentialAction.NoAction,
    ReferentialAction OnUpdate = ReferentialAction.NoAction,
    bool IsNotForReplication = false,
    bool IsDisabled = false,
    bool IsNotTrusted = false
);

/// <summary>
/// Definición de una tabla o de un tipo tabla (este último sin claves foráneas).
/// </summary>
internal sealed record TableDefinition(
    IReadOnlyList<ColumnDefinition> Columns,
    IReadOnlyList<IndexDefinition> Indexes,
    IReadOnlyList<CheckDefinition> Checks,
    IReadOnlyList<ForeignKeyDefinition> ForeignKeys
);

/// <param name="Definition">Texto original de <c>sys.sql_modules.definition</c>.</param>
internal sealed record ModuleDefinition(
    string Definition,
    bool UsesAnsiNulls = true,
    bool UsesQuotedIdentifier = true,
    bool IsDisabledTrigger = false
);

internal sealed record SequenceDefinition(
    string DataType,
    string StartValue,
    string Increment,
    string MinimumValue,
    string MaximumValue,
    bool IsCycling,
    bool IsCached,
    int? CacheSize
);

internal sealed record AliasTypeDefinition(
    string BaseType,
    bool IsNullable,
    IReadOnlyList<CheckDefinition>? Checks = null,
    IReadOnlyList<string>? EnumValues = null);

internal sealed class CatalogDetails
{
    /// <summary>
    /// Tablas y tipos tabla, por el id del objeto seleccionado.
    /// </summary>
    public Dictionary<DbObjectId, TableDefinition> Tables { get; } = [];

    public Dictionary<DbObjectId, ModuleDefinition> Modules { get; } = [];

    /// <summary>
    /// Índices de las vistas indexadas, por id de la vista.
    /// </summary>
    public Dictionary<DbObjectId, IReadOnlyList<IndexDefinition>> ViewIndexes { get; } = [];

    public Dictionary<DbObjectId, SequenceDefinition> Sequences { get; } = [];

    public Dictionary<DbObjectId, AliasTypeDefinition> AliasTypes { get; } = [];
}
