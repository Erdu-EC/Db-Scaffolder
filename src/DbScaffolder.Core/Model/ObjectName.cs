using System.Text;

namespace DbScaffolder.Model;

/// <summary>
/// Nombre calificado por esquema de un objeto de base de datos. Las búsquedas en el catálogo usan
/// <see cref="Comparer"/>, que ignora mayúsculas como lo hace SQL Server con su collation habitual.
/// </summary>
internal readonly record struct ObjectName(string Schema, string Name)
{
    public static IEqualityComparer<ObjectName> Comparer { get; } = new IgnoreCaseComparer();

    public string Quoted
    {
        get
        {
            return $"{Quote(Schema)}.{Quote(Name)}";
        }
    }

    public static string Quote(string identifier)
    {
        return $"[{identifier.Replace("]", "]]", StringComparison.Ordinal)}]";
    }

    /// <summary>
    /// Acepta <c>Esquema.Objeto</c> y <c>[Esquema].[Objeto]</c> (con <c>]]</c> como escape dentro de corchetes).
    /// </summary>
    public static bool TryParse(string? value, out ObjectName name)
    {
        name = default;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var text = value.Trim();
        var parts = new List<string>();
        var current = new StringBuilder();
        var index = 0;

        while (index < text.Length)
        {
            var character = text[index];

            if (character == '[')
            {
                index++;

                while (true)
                {
                    if (index >= text.Length)
                    {
                        return false;
                    }

                    if (text[index] == ']')
                    {
                        if (index + 1 < text.Length && text[index + 1] == ']')
                        {
                            current.Append(']');
                            index += 2;
                            continue;
                        }

                        index++;
                        break;
                    }

                    current.Append(text[index]);
                    index++;
                }

                continue;
            }

            if (character == '.')
            {
                parts.Add(current.ToString());
                current.Clear();
                index++;
                continue;
            }

            current.Append(character);
            index++;
        }

        parts.Add(current.ToString());

        if (parts.Count != 2 || parts.Exists(part => part.Trim().Length == 0))
        {
            return false;
        }

        name = new ObjectName(parts[0].Trim(), parts[1].Trim());
        return true;
    }

    public static ObjectName Parse(string value)
    {
        if (!TryParse(value, out var name))
        {
            throw new FormatException($"'{value}' is not a schema-qualified object name (expected 'Schema.Object').");
        }

        return name;
    }

    public override string ToString()
    {
        return $"{Schema}.{Name}";
    }

    private sealed class IgnoreCaseComparer : IEqualityComparer<ObjectName>
    {
        public bool Equals(ObjectName x, ObjectName y)
        {
            return string.Equals(x.Schema, y.Schema, StringComparison.OrdinalIgnoreCase)
                && string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);
        }

        public int GetHashCode(ObjectName obj)
        {
            return HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Schema),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Name));
        }
    }
}
