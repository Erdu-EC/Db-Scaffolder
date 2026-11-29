using System.Globalization;
using DbScaffolder.Model;

namespace DbScaffolder.Scripting;

/// <summary>
/// Convención de rutas de los scripts: <c>{app|dependencies}/{categoría}/{NNN}_{Esquema}.{Objeto}.sql</c> para el
/// esquema y <c>{NNN}_{Esquema}.{Tabla}.sql</c> para los datos. <c>app/</c> son los objetos declarados y
/// <c>dependencies/</c> lo que se trajo por dependencia. El número es el orden de creación, compartido entre ambas
/// carpetas (y con los datos, que se numeran a continuación del último objeto). Los scripts se ordenan por nombre
/// de archivo al aplicarse. Las rutas son relativas a su carpeta de salida (<c>schema/</c> o <c>seeds/</c>).
/// </summary>
internal sealed class ScriptLayout
{
    private const string RootFolder = "app";
    private const string DependencyFolder = "dependencies";
    private const string SchemasFolder = "schemas";
    private const int MinimumWidth = 3;

    private static readonly HashSet<char> InvalidFileNameCharacters =
        [.. Path.GetInvalidFileNameChars(), '/', '\\', ':', '*', '?', '"', '<', '>', '|'];

    private readonly int _objectCount;
    private readonly int _width;

    /// <param name="objectCount">Objetos que se generan.</param>
    /// <param name="seedScriptCount">Scripts de datos con contenido (los de tablas sin filas no cuentan).</param>
    public ScriptLayout(int objectCount, int seedScriptCount)
    {
        _objectCount = objectCount;
        _width = Math.Max(MinimumWidth, (objectCount + seedScriptCount).ToString(CultureInfo.InvariantCulture).Length);
    }

    /// <summary>
    /// Script que crea los esquemas faltantes; el número 0 lo deja antes de todo objeto.
    /// </summary>
    public string SchemasPath()
    {
        return $"{DependencyFolder}/{SchemasFolder}/{Number(0)}_Schemas.sql";
    }

    /// <param name="creationIndex">Posición del objeto en el orden de creación, desde 0.</param>
    public string ObjectPath(DbObject obj, int creationIndex, bool isRoot)
    {
        var folder = isRoot ? RootFolder : DependencyFolder;
        return $"{folder}/{obj.Kind.Category()}/{Number(creationIndex + 1)}_{FileName(obj.Name)}.sql";
    }

    /// <param name="seedIndex">Posición del script entre los de datos con contenido, desde 0.</param>
    public string SeedPath(ObjectName table, int seedIndex)
    {
        return $"{Number(_objectCount + seedIndex + 1)}_{FileName(table)}.sql";
    }

    private static string FileName(ObjectName name)
    {
        return $"{FileSafe(name.Schema)}.{FileSafe(name.Name)}";
    }

    private static string FileSafe(string name)
    {
        return new string(name.Select(character => InvalidFileNameCharacters.Contains(character) ? '_' : character).ToArray());
    }

    private string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture).PadLeft(_width, '0');
    }
}
