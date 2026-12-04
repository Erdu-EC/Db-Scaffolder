using System.Globalization;
using DbScaffolder.Model;

namespace DbScaffolder.Scripting;

internal static class ScriptLayout
{
    private const string RootFolder = "app";
    private const string DependencyFolder = "dependencies";
    private const string SchemasFolder = "schemas";
    private const int MinimumWidth = 3;

    private static readonly HashSet<char> InvalidFileNameCharacters =
        [.. Path.GetInvalidFileNameChars(), '/', '\\', ':', '*', '?', '"', '<', '>', '|'];

    public static string SchemasPath()
    {
        return $"{DependencyFolder}/{SchemasFolder}/{Number(0)}_Schemas.sql";
    }

    public static string ObjectPath(DbObject obj, int round, bool isRoot)
    {
        var folder = isRoot ? RootFolder : DependencyFolder;
        return $"{folder}/{obj.Kind.Category()}/{Number(round)}_{FileName(obj.Name)}.sql";
    }

    public static string SeedPath(ObjectName table, int round)
    {
        return $"S{Number(round)}_{FileName(table)}.sql";
    }

    private static string FileName(ObjectName name)
    {
        return $"{FileSafe(name.Schema)}.{FileSafe(name.Name)}";
    }

    private static string FileSafe(string name)
    {
        return new string(name.Select(character => InvalidFileNameCharacters.Contains(character) ? '_' : character).ToArray());
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture).PadLeft(MinimumWidth, '0');
    }
}
