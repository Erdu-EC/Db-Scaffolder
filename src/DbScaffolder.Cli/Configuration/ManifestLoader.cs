using DbScaffolder.Model;

namespace DbScaffolder.Configuration;

/// <summary>
/// Del archivo del manifiesto a <see cref="ScaffoldSettings"/>: lee, valida y resuelve rutas y conexión, en ese orden
/// (el primer error que se encuentra es el que se informa).
/// </summary>
internal static class ManifestLoader
{
    public static ScaffoldSettings Load(string manifestPath)
    {
        return Load(manifestPath, Environment.GetEnvironmentVariable);
    }

    /// <param name="environment">Lee una variable de entorno (<c>null</c> si no existe); inyectable para las pruebas.</param>
    public static ScaffoldSettings Load(string manifestPath, Func<string, string?> environment)
    {
        var fullPath = Path.GetFullPath(manifestPath);
        var manifest = ManifestReader.Read(fullPath);
        var baseDirectory = Path.GetDirectoryName(fullPath)!;

        ManifestValidator.RequireValidCollections(manifest);
        ManifestValidator.RequireDatabaseEngine(manifest);
        ManifestValidator.RequireOutputDirectory(manifest);

        IReadOnlyList<ObjectName> scaffoldConfigEntities = manifest.ScaffoldConfig is null
            ? []
            : ScaffoldConfigReader.Read(Path.GetFullPath(manifest.ScaffoldConfig, baseDirectory));

        var (resolution, seedTables) = ManifestValidator.BuildResolution(manifest, scaffoldConfigEntities);

        return new ScaffoldSettings(
            fullPath,
            manifest.DatabaseEngine,
            new ConnectionStringResolver(environment).Resolve(manifest, baseDirectory),
            Path.GetFullPath(manifest.OutputDir, baseDirectory),
            resolution,
            seedTables);
    }
}
