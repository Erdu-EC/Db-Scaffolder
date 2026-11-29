namespace DbScaffolder.Model;

/// <param name="TypeName">Nombre del tipo de sistema (<c>int</c>, <c>nvarchar</c>...), como lo informa el lector.</param>
internal sealed record SeedColumn(string Name, string TypeName, bool IsIdentity);

/// <summary>
/// Filas de una tabla semilla tal como las devuelve la base: una lista de valores por fila, en el orden de
/// <paramref name="Columns"/>. <c>null</c> es <c>NULL</c> de SQL; los decimales llegan como
/// <see cref="System.Data.SqlTypes.SqlDecimal"/>.
/// </summary>
internal sealed record SeedTableData(
    ObjectName Table,
    IReadOnlyList<SeedColumn> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows);
