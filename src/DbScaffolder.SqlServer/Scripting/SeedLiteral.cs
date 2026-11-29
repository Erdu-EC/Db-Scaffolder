using System.Data.SqlTypes;
using System.Globalization;
using System.Text;

namespace DbScaffolder.Scripting;

/// <summary>
/// Convierte el valor de una columna en un literal T-SQL que no depende de la cultura, el idioma ni el
/// <c>DATEFORMAT</c> de quien ejecute el script.
/// </summary>
internal static class SeedLiteral
{
    private static readonly HashSet<string> SupportedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "bit", "tinyint", "smallint", "int", "bigint", "decimal", "numeric", "money", "smallmoney", "float", "real",
        "char", "varchar", "nchar", "nvarchar", "text", "ntext", "xml", "uniqueidentifier",
        "date", "smalldatetime", "datetime", "datetime2", "datetimeoffset", "time",
        "binary", "varbinary", "image"
    };

    private static readonly HashSet<string> NotOrderable = new(StringComparer.OrdinalIgnoreCase)
    {
        "text", "ntext", "image", "xml"
    };

    public static bool IsSupported(string typeName)
    {
        return SupportedTypes.Contains(typeName);
    }

    public static bool IsOrderable(string typeName)
    {
        return IsSupported(typeName) && !NotOrderable.Contains(typeName);
    }

    public static string Format(string typeName, object value)
    {
        var invariant = CultureInfo.InvariantCulture;

        switch (typeName.ToLowerInvariant())
        {
            case "bit":
                return (bool)value ? "1" : "0";
            case "tinyint" or "smallint" or "int" or "bigint":
                return Convert.ToString(value, invariant)!;
            case "decimal" or "numeric":
                return value is SqlDecimal sqlDecimal
                    ? sqlDecimal.ToString().Replace(',', '.')
                    : Convert.ToString(value, invariant)!;
            case "money" or "smallmoney":
                return Convert.ToString(value, invariant)!;
            case "float":
                return ((double)value).ToString("R", invariant);
            case "real":
                return ((float)value).ToString("R", invariant);
            case "char" or "varchar" or "nchar" or "nvarchar" or "text" or "ntext" or "xml":
                return Text((string)value);
            case "uniqueidentifier":
                return $"'{(Guid)value:D}'";
            case "date":
                return $"'{(DateTime)value:yyyy-MM-dd}'";
            case "smalldatetime":
                return $"'{(DateTime)value:yyyy-MM-ddTHH:mm:ss}'";
            case "datetime":
                return $"'{((DateTime)value).ToString("yyyy-MM-ddTHH:mm:ss.fff", invariant)}'";
            case "datetime2":
                return $"'{((DateTime)value).ToString("yyyy-MM-ddTHH:mm:ss.fffffff", invariant)}'";
            case "datetimeoffset":
                return $"'{((DateTimeOffset)value).ToString("yyyy-MM-ddTHH:mm:ss.fffffffzzz", invariant)}'";
            case "time":
                return $"'{((TimeSpan)value).ToString(@"hh\:mm\:ss\.fffffff", invariant)}'";
            case "binary" or "varbinary" or "image":
                return "0x" + Convert.ToHexString((byte[])value);
            default:
                throw new NotSupportedException($"Seed values of type '{typeName}' are not supported.");
        }
    }

    /// <summary>
    /// Literal Unicode. Los saltos de línea se escriben con <c>NCHAR</c>: el script se normaliza a LF y git puede
    /// cambiar los fines de línea, y los datos no deben variar con eso.
    /// </summary>
    private static string Text(string value)
    {
        var escaped = value.Replace("'", "''", StringComparison.Ordinal);

        if (!escaped.Contains('\r', StringComparison.Ordinal) && !escaped.Contains('\n', StringComparison.Ordinal))
        {
            return $"N'{escaped}'";
        }

        var result = new StringBuilder();

        // Concatenar literales de nvarchar(4000) trunca a 4000: con un operando max el resultado es max.
        if (escaped.Length > 2000)
        {
            result.Append("CAST(N'' AS nvarchar(max)) + ");
        }

        var segment = new StringBuilder();

        foreach (var character in escaped)
        {
            if (character is '\r' or '\n')
            {
                if (segment.Length > 0)
                {
                    result.Append("N'").Append(segment).Append("' + ");
                    segment.Clear();
                }

                result.Append(character == '\r' ? "NCHAR(13)" : "NCHAR(10)").Append(" + ");
            }
            else
            {
                segment.Append(character);
            }
        }

        if (segment.Length > 0)
        {
            result.Append("N'").Append(segment).Append('\'');
        }
        else
        {
            result.Length -= " + ".Length;
        }

        return result.ToString();
    }
}
