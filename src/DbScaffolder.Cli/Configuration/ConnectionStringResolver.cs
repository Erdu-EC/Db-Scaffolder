using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using DbScaffolder.Common;

namespace DbScaffolder.Configuration;

/// <summary>
/// Resuelve las cadenas nombradas usando la configuración del proyecto de inicio.
/// </summary>
internal sealed partial class ConnectionStringResolver
{
    private readonly Func<string, string?> _environment;

    public ConnectionStringResolver(Func<string, string?> environment)
    {
        _environment = environment;
    }

    public string Resolve(ScaffoldManifest manifest, string baseDirectory)
    {
        var connectionString = manifest.ConnectionString;
        var match = NamedConnectionString().Match(connectionString);

        if (match.Success)
        {
            var key = match.Groups["name"].Value;
            connectionString = _environment($"ConnectionStrings__{key}")
                ?? ResolveFromStartupProject(manifest, baseDirectory, key);
        }

        return ExpandVariables(connectionString);
    }

    private static string ResolveFromStartupProject(ScaffoldManifest manifest, string baseDirectory, string key)
    {
        if (manifest.StartupProject is null)
        {
            throw new ConfigurationException(
                $"Connection string '{key}' uses Name= and requires 'startupProject' in the manifest.");
        }

        var projectPath = Path.GetFullPath(manifest.StartupProject, baseDirectory);
        var helperPath = Path.Combine(AppContext.BaseDirectory, "DbScaffolder.StartupResolver.dll");

        if (!File.Exists(helperPath))
        {
            throw new ConfigurationException(
                $"Startup configuration resolver was not found: {helperPath}. Reinstall or rebuild DbScaffolder.");
        }

        try
        {
            var startInfo = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = Path.GetDirectoryName(projectPath)!,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add(helperPath);
            startInfo.ArgumentList.Add(projectPath);
            startInfo.ArgumentList.Add(key);

            using var process = Process.Start(startInfo)
                ?? throw new ConfigurationException("Could not start the startup configuration resolver.");
            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();
            process.WaitForExit();
            var output = outputTask.GetAwaiter().GetResult();
            var error = errorTask.GetAwaiter().GetResult();

            if (process.ExitCode != 0)
            {
                throw new ConfigurationException(
                    $"Could not resolve connection string '{key}' from startup project {projectPath}: {error.Trim()}");
            }

            return output.TrimEnd('\r', '\n');
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new ConfigurationException(
                $"Could not run the .NET SDK to resolve startup project configuration: {exception.Message}",
                exception);
        }
    }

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

    [GeneratedRegex(@"^\s*Name\s*=\s*(?<name>[^;]+?)\s*;?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex NamedConnectionString();
}
