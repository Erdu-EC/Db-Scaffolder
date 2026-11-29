using DbScaffolder.Common;
using DbScaffolder.Model;
using DbScaffolder.Planning;

namespace DbScaffolder.Configuration;

/// <summary>
/// Reglas del manifiesto y su conversión a las opciones del plan. Puro: lo que necesita del disco
/// (entidades del scaffold config, cadena de conexión) llega ya leído.
/// </summary>
internal static class ManifestValidator
{
    public static void RequireValidCollections(ScaffoldManifest manifest)
    {
        if (string.IsNullOrWhiteSpace(manifest.ConnectionString))
        {
            throw new ConfigurationException("The manifest must define 'connectionString'.");
        }

        if (manifest.AppSettings is null)
        {
            throw new ConfigurationException("'appSettings' must be a list of file paths.");
        }

        if (manifest.AppSettings.Any(string.IsNullOrWhiteSpace))
        {
            throw new ConfigurationException("'appSettings' cannot contain an empty file path.");
        }

        if (manifest.ScaffoldConfig is not null && string.IsNullOrWhiteSpace(manifest.ScaffoldConfig))
        {
            throw new ConfigurationException("'scaffoldConfig' must be a file path when specified.");
        }
    }

    public static void RequireDatabaseEngine(ScaffoldManifest manifest)
    {
        if (!string.Equals(manifest.DatabaseEngine, "SqlServer", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(manifest.DatabaseEngine, "Postgres", StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationException(
                "The manifest must define 'databaseEngine' as 'SqlServer' or 'Postgres'.");
        }
    }

    public static void RequireOutputDirectory(ScaffoldManifest manifest)
    {
        if (string.IsNullOrWhiteSpace(manifest.OutputDir))
        {
            throw new ConfigurationException("The manifest must define 'outputDir'.");
        }
    }

    /// <param name="scaffoldConfigEntities">Entidades del scaffold config; vacío si el manifiesto no lo usa.</param>
    public static (ResolutionOptions Resolution, IReadOnlyList<ObjectName> SeedTables) BuildResolution(
        ScaffoldManifest manifest,
        IReadOnlyList<ObjectName> scaffoldConfigEntities)
    {
        var seedTables = ParseSchemaObjects(manifest.SeedData, "seedData").Distinct(ObjectName.Comparer).ToList();

        // Las entidades del scaffold config y las tablas semilla (su tabla debe existir en el destino) son objetos
        // declarados más; uno repetido cuenta una sola vez.
        var databaseObjects = ParseSchemaObjects(manifest.DatabaseObjects, "databaseObjects")
            .Concat(scaffoldConfigEntities)
            .Concat(seedTables)
            .Distinct(ObjectName.Comparer)
            .ToList();

        if (databaseObjects.Count == 0)
        {
            throw new ConfigurationException(
                "The manifest must define at least one object in 'databaseObjects', one table in 'seedData' or one entity in 'scaffoldConfig'.");
        }

        var resolution = new ResolutionOptions(
            databaseObjects,
            ParseSchemaObjects(manifest.ExcludeDatabaseObjects, "excludeDatabaseObjects"),
            manifest.FollowForeignKeys,
            manifest.IncludeTriggers);

        return (resolution, seedTables);
    }

    /// <summary>
    /// Objetos agrupados por esquema (<c>{ "GL": ["Journal"] }</c>), la forma de <c>databaseObjects</c>,
    /// <c>excludeDatabaseObjects</c> y <c>seedData</c>.
    /// </summary>
    private static List<ObjectName> ParseSchemaObjects(
        IReadOnlyDictionary<string, IReadOnlyList<string>> objectsBySchema,
        string property)
    {
        if (objectsBySchema is null)
        {
            throw new ConfigurationException($"'{property}' must be an object grouped by schema.");
        }

        var names = new List<ObjectName>();

        foreach (var (schema, objects) in objectsBySchema)
        {
            if (string.IsNullOrWhiteSpace(schema))
            {
                throw new ConfigurationException($"'{property}' has a schema with an empty name.");
            }

            if (objects is null)
            {
                throw new ConfigurationException($"'{property}.{schema}' must be a list of object names.");
            }

            foreach (var name in objects)
            {
                if (string.IsNullOrWhiteSpace(name))
                {
                    throw new ConfigurationException($"'{property}.{schema}' has an empty object name.");
                }

                names.Add(new ObjectName(schema.Trim(), name.Trim()));
            }
        }

        return names;
    }
}
