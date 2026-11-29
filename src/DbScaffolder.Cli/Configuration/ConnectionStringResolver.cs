using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text;
using DbScaffolder.Common;

namespace DbScaffolder.Configuration;

/// <summary>
/// Resuelve la cadena de conexión del manifiesto. El entorno se inyecta (<c>nombre</c> a valor, o <c>null</c> si la
/// variable no existe) para no depender de las variables reales del proceso.
/// </summary>
internal sealed partial class ConnectionStringResolver
{
    private readonly Func<string, string?> _environment;

    public ConnectionStringResolver(Func<string, string?> environment)
    {
        _environment = environment;
    }

    /// <summary>
    /// <c>Name=&lt;clave&gt;</c> se busca en <c>ConnectionStrings</c> de los appsettings (el último que la define
    /// gana) y la variable de entorno <c>ConnectionStrings__&lt;clave&gt;</c> tiene prioridad sobre ellos.
    /// </summary>
    public string Resolve(ScaffoldManifest manifest, string baseDirectory)
    {
        var connectionString = manifest.ConnectionString;
        var match = NamedConnectionString().Match(connectionString);

        if (match.Success)
        {
            var key = match.Groups["name"].Value;
            connectionString = _environment($"ConnectionStrings__{key}")
                ?? FindInAppSettings(manifest.AppSettings, key, baseDirectory)
                ?? throw new ConfigurationException(
                    $"Connection string '{key}' not found in ConnectionStrings of: "
                    + $"{string.Join(", ", manifest.AppSettings)} (nor in the ConnectionStrings__{key} variable).");
        }

        return ExpandVariables(connectionString);
    }

    /// <summary>
    /// Reemplaza <c>%VARIABLE%</c> con el entorno inyectado, como <see cref="Environment.ExpandEnvironmentVariables"/>:
    /// una variable inexistente deja su texto sin cambios.
    /// </summary>
    private string ExpandVariables(string text)
    {
        var result = new StringBuilder();
        var position = 0;

        while (position < text.Length)
        {
            var open = text.IndexOf('%', position);
            var close = open < 0 ? -1 : text.IndexOf('%', open + 1);

            if (close < 0)
            {
                result.Append(text, position, text.Length - position);
                break;
            }

            var value = close > open + 1 ? _environment(text.Substring(open + 1, close - open - 1)) : null;
            result.Append(text, position, open - position);

            if (value is null)
            {
                // El segundo % puede abrir otra variable.
                result.Append(text, open, close - open);
                position = close;
            }
            else
            {
                result.Append(value);
                position = close + 1;
            }
        }

        return result.ToString();
    }

    private static string? FindInAppSettings(IReadOnlyList<string> files, string key, string baseDirectory)
    {
        string? found = null;

        foreach (var file in files)
        {
            var path = Path.GetFullPath(file, baseDirectory);

            // Igual que en ASP.NET Core, un appsettings ausente (p. ej. el de Development, ignorado por git) no es error.
            if (!File.Exists(path))
            {
                continue;
            }

            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(path), JsonLookup.Lenient);

                if (JsonLookup.TryGetProperty(document.RootElement, "ConnectionStrings", out var section)
                    && JsonLookup.TryGetProperty(section, key, out var value)
                    && value.ValueKind == JsonValueKind.String)
                {
                    found = value.GetString();
                }
            }
            catch (JsonException exception)
            {
                throw new ConfigurationException($"Invalid appsettings file {path}: {exception.Message}", exception);
            }
        }

        return found;
    }

    [GeneratedRegex(@"^\s*Name\s*=\s*(?<name>[^;]+?)\s*;?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex NamedConnectionString();
}
