namespace DbScaffolder.Model;

// Filas tal como salen de las vistas de catálogo. DatabaseCatalog.Create las convierte en el grafo de dependencias.

/// <param name="TypeCode">Valor de <c>sys.objects.type</c> sin espacios (<c>U</c>, <c>V</c>, <c>P</c>, <c>TR</c>...).</param>
/// <param name="ParentObjectId"><c>0</c> si el objeto no tiene padre.</param>
internal sealed record ObjectRow(int ObjectId, string Schema, string Name, string TypeCode, int ParentObjectId);

internal sealed record TypeRow(
    int UserTypeId,
    string Schema,
    string Name,
    bool IsTableType,
    bool IsAssemblyType,
    int? TypeTableObjectId
);

/// <summary>
/// Fila de <c>sys.sql_expression_dependencies</c>. <see cref="ReferencedId"/> es nulo cuando SQL Server no resolvió
/// la referencia (resolución diferida, otra base de datos, nombre sin esquema).
/// </summary>
internal sealed record DependencyRow(
    int ReferencingId,
    DbObjectClass ReferencedClass,
    int? ReferencedId,
    string? ReferencedSchema,
    string ReferencedName,
    string? ReferencedDatabase,
    string? ReferencedServer
);

/// <summary>
/// Columna/parámetro que usa un tipo de usuario, o tipo cuyo tipo base también es un tipo de usuario.
/// </summary>
internal sealed record TypeUsageRow(int ObjectId, int UserTypeId);

internal sealed record ForeignKeyRow(string Name, int ParentObjectId, int ReferencedObjectId);
