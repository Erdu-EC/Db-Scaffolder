using System.Globalization;
using DbScaffolder.Model;

namespace DbScaffolder.SqlServer;

internal static class SqlTypeFormatter
{
    /// <summary>
    /// Formatea un tipo a partir de <c>sys.types</c> + <c>sys.columns</c> (<c>max_length</c> en bytes, <c>-1</c> para
    /// <c>max</c>).
    /// </summary>
    public static string Format(
        string typeName,
        bool isUserDefined,
        string? typeSchema,
        int maxLength,
        int precision,
        int scale)
    {
        if (isUserDefined)
        {
            return new ObjectName(typeSchema ?? "dbo", typeName).Quoted;
        }

        var name = typeName.ToLowerInvariant();

        return name switch
        {
            "varchar" or "char" or "varbinary" or "binary" => $"{name}({Length(maxLength)})",
            "nvarchar" or "nchar" => $"{name}({(maxLength == -1 ? "max" : (maxLength / 2).ToString(CultureInfo.InvariantCulture))})",
            "decimal" or "numeric" => $"{name}({precision}, {scale})",
            "datetime2" or "time" or "datetimeoffset" => $"{name}({scale})",
            _ => name
        };
    }

    private static string Length(int maxLength)
    {
        return maxLength == -1 ? "max" : maxLength.ToString(CultureInfo.InvariantCulture);
    }
}
