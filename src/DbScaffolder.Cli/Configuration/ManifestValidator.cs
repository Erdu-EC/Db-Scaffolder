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

        if (manifest.StartupProject is not null && string.IsNullOrWhiteSpace(manifest.StartupProject))
        {
            throw new ConfigurationException("'startupProject' must be a project file path when specified.");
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

    public static void RequireScaffoldConfigurations(ScaffoldManifest manifest)
    {
        if (manifest.Scaffold is null || manifest.Scaffold.Count == 0)
        {
            throw new ConfigurationException("The manifest must define at least one entry in 'scaffold'.");
        }

        RequireValidScaffoldConfigurations(manifest);
    }

    public static void RequireValidScaffoldConfigurations(ScaffoldManifest manifest)
    {
        if (manifest.Scaffold is null)
        {
            throw new ConfigurationException("'scaffold' must be a list of configurations.");
        }

        foreach (var configuration in manifest.Scaffold)
        {
            if (configuration is null)
            {
                throw new ConfigurationException("'scaffold' must not contain null entries.");
            }

            RequireValue(configuration.Name, "name");
            RequireValue(configuration.ProjectPath, "projectPath");
            RequireValue(configuration.StartupProject, "startupProject");
            RequireValue(configuration.OutputDir, "outputDir");
            RequireValue(configuration.ContextDir, "contextDir");
            RequireValue(configuration.ContextName, "contextName");

            RequireOptionalValue(configuration.EntityNamespace, "entityNamespace");
            RequireOptionalValue(configuration.ContextNamespace, "contextNamespace");

            if (configuration.Schemas is null)
            {
                throw new ConfigurationException("'scaffold.schemas' must be an object grouped by schema.");
            }

            foreach (var (schema, tables) in configuration.Schemas)
            {
                if (string.IsNullOrWhiteSpace(schema))
                {
                    throw new ConfigurationException("'scaffold.schemas' has a schema with an empty name.");
                }

                if (tables is null || tables.Any(string.IsNullOrWhiteSpace))
                {
                    throw new ConfigurationException(
                        $"'scaffold.schemas.{schema}' must contain non-empty table names.");
                }
            }
        }
    }

    public static (ResolutionOptions Resolution, IReadOnlyList<ObjectName> SeedTables) BuildResolution(
        ScaffoldManifest manifest)
    {
        var seedTables = ParseSchemaObjects(manifest.SeedData, "seedData").Distinct(ObjectName.Comparer).ToList();
        var scaffoldObjects = manifest.Scaffold
            .SelectMany(configuration => ParseSchemaObjects(configuration.Schemas, "scaffold.schemas"))
            .Distinct(ObjectName.Comparer)
            .ToList();
        var scaffoldSchemas = manifest.Scaffold
            .SelectMany(configuration => configuration.Schemas
                .Where(schema => schema.Value.Count == 0)
                .Select(schema => schema.Key.Trim()))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var includeAllScaffoldableObjects = manifest.Scaffold.Any(configuration => configuration.Schemas.Count == 0);

        // Las tablas del scaffold y las semillas se agregan a los objetos declarados; un repetido cuenta una sola vez.
        var databaseObjects = ParseSchemaObjects(manifest.DatabaseObjects, "databaseObjects")
            .Concat(scaffoldObjects)
            .Concat(seedTables)
            .Distinct(ObjectName.Comparer)
            .ToList();

        if (databaseObjects.Count == 0 && scaffoldSchemas.Count == 0 && !includeAllScaffoldableObjects)
        {
            throw new ConfigurationException(
                "The manifest must define at least one object in 'databaseObjects', one table in 'seedData' or one object in 'scaffold'.");
        }

        var resolution = new ResolutionOptions(
            databaseObjects,
            ParseSchemaObjects(manifest.ExcludeDatabaseObjects, "excludeDatabaseObjects"),
            manifest.FollowForeignKeys,
            manifest.IncludeTriggers,
            scaffoldSchemas,
            includeAllScaffoldableObjects);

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

    private static void RequireValue(string? value, string property)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationException($"Each 'scaffold' entry must define '{property}'.");
        }
    }

    private static void RequireOptionalValue(string? value, string property)
    {
        if (value is not null && string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationException($"'scaffold.{property}' must not be empty when specified.");
        }
    }
}
