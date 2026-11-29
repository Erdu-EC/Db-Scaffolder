using System.Text.Json;
using DbScaffolder.Common;
using DbScaffolder.Model;

namespace DbScaffolder.Configuration;

/// <summary>
/// Lee el <c>scaffold.config.json</c> de EF Core: sus tablas y vistas son objetos declarados.
/// </summary>
internal static class ScaffoldConfigReader
{
    /// <summary>
    /// Entidades (tablas y vistas): entradas de <c>schemas</c> de cada contexto.
    /// </summary>
    public static IReadOnlyList<ObjectName> Read(string path)
    {
        if (!File.Exists(path))
        {
            throw new ConfigurationException($"Scaffold config not found: {path}");
        }

        var names = new List<ObjectName>();

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path), JsonLookup.Lenient);
            var root = document.RootElement;
            if (root.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))
            {
                throw new ConfigurationException($"Invalid scaffold config {path}: expected an object or array of contexts.");
            }

            var contexts = root.ValueKind == JsonValueKind.Array
                ? root.EnumerateArray().ToList()
                : [root];
            foreach (var context in contexts)
            {
                if (context.ValueKind != JsonValueKind.Object)
                {
                    throw new ConfigurationException(
                        $"Invalid scaffold config {path}: each context must be an object.");
                }

                if (!JsonLookup.TryGetProperty(context, "schemas", out var schemas))
                {
                    continue;
                }

                if (schemas.ValueKind != JsonValueKind.Object)
                {
                    throw new ConfigurationException(
                        $"Invalid scaffold config {path}: 'schemas' must be an object grouped by schema.");
                }

                foreach (var schema in schemas.EnumerateObject())
                {
                    if (string.IsNullOrWhiteSpace(schema.Name))
                    {
                        throw new ConfigurationException(
                            $"Invalid scaffold config {path}: 'schemas' has an empty schema name.");
                    }

                    if (schema.Value.ValueKind != JsonValueKind.Array)
                    {
                        throw new ConfigurationException(
                            $"Invalid scaffold config {path}: 'schemas.{schema.Name}' must be a list.");
                    }

                    foreach (var entity in schema.Value.EnumerateArray())
                    {
                        var name = entity.ValueKind == JsonValueKind.String ? entity.GetString() : null;
                        if (string.IsNullOrWhiteSpace(name))
                        {
                            throw new ConfigurationException(
                                $"Invalid scaffold config {path}: 'schemas.{schema.Name}' must contain non-empty entity names.");
                        }

                        names.Add(new ObjectName(schema.Name.Trim(), name.Trim()));
                    }
                }
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            throw new ConfigurationException($"Invalid scaffold config {path}: {exception.Message}", exception);
        }

        return names;
    }
}
