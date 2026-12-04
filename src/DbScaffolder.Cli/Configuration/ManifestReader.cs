using System.Text.Json;
using DbScaffolder.Common;

namespace DbScaffolder.Configuration;

/// <summary>
/// Lee <c>database.manifest.json</c> a <see cref="ScaffoldManifest"/>, sin interpretar su contenido.
/// </summary>
internal static class ManifestReader
{
    /// <param name="fullPath">Ruta absoluta del manifiesto.</param>
    public static ScaffoldManifest Read(string fullPath)
    {
        if (!File.Exists(fullPath))
        {
            throw new ConfigurationException($"Manifest not found: {fullPath}");
        }

        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(fullPath), ManifestJsonContext.Default.ScaffoldManifest)
                ?? throw new ConfigurationException($"Manifest is empty: {fullPath}");
        }
        catch (JsonException exception)
        {
            throw new ConfigurationException($"Invalid manifest {fullPath}: {exception.Message}", exception);
        }
    }
}
