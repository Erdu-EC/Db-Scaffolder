using System.Collections.Concurrent;

namespace DbScaffolder.SqlServer;

/// <summary>
/// Las consultas de <c>SqlServer/Queries/*.sql</c>, incrustadas en el ensamblado con un nombre lógico estable
/// (<c>queries/&lt;Nombre&gt;.sql</c>, independiente del namespace). Se leen una vez y quedan en caché.
/// </summary>
internal static class SqlQueries
{
    public const string Database = "Database";
    public const string Objects = "Objects";
    public const string Types = "Types";
    public const string Dependencies = "Dependencies";
    public const string TypeUsages = "TypeUsages";
    public const string ForeignKeys = "ForeignKeys";
    public const string Tables = "Tables";
    public const string Columns = "Columns";
    public const string Indexes = "Indexes";
    public const string IndexColumns = "IndexColumns";
    public const string Checks = "Checks";
    public const string ForeignKeyColumns = "ForeignKeyColumns";
    public const string Modules = "Modules";
    public const string Sequences = "Sequences";
    public const string AliasTypes = "AliasTypes";

    private const string ResourcePrefix = "queries/";

    private static readonly ConcurrentDictionary<string, string> Cache = new(StringComparer.Ordinal);

    public static IReadOnlyList<string> Names { get; } =
    [
        Database, Objects, Types, Dependencies, TypeUsages, ForeignKeys, Tables, Columns, Indexes, IndexColumns,
        Checks, ForeignKeyColumns, Modules, Sequences, AliasTypes
    ];

    /// <summary>
    /// Nombre lógico del recurso incrustado de <paramref name="name"/>.
    /// </summary>
    public static string ResourceName(string name)
    {
        return $"{ResourcePrefix}{name}.sql";
    }

    public static string Get(string name)
    {
        return Cache.GetOrAdd(name, Load);
    }

    private static string Load(string name)
    {
        var resourceName = ResourceName(name);
        using var stream = typeof(SqlQueries).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded query '{resourceName}' not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
