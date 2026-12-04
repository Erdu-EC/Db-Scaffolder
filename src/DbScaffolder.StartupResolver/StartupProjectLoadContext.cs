using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using DbScaffolder.Common;

namespace DbScaffolder.Configuration;

internal sealed class StartupProjectLoadContext : AssemblyLoadContext
{
    private static readonly Lazy<List<InstalledFramework>> InstalledFrameworks =
        new(ReadInstalledFrameworks);
    private readonly AssemblyDependencyResolver _resolver;
    private readonly IReadOnlyList<string> _sharedFrameworkDirectories;

    public StartupProjectLoadContext(string assemblyPath)
        : base(isCollectible: true)
    {
        _resolver = new AssemblyDependencyResolver(assemblyPath);
        _sharedFrameworkDirectories = GetSharedFrameworkDirectories(assemblyPath);
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (assemblyName.Name == "System.Diagnostics.DiagnosticSource")
        {
            return Default.LoadFromAssemblyName(assemblyName);
        }

        var assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);

        if (assemblyPath is not null)
        {
            return LoadFromAssemblyPath(assemblyPath);
        }

        if (assemblyName.Name is { } name
            && (name.StartsWith("Microsoft.Extensions.", StringComparison.Ordinal)
                || name.StartsWith("Microsoft.AspNetCore.", StringComparison.Ordinal)
                || name.Equals("Microsoft.AspNetCore", StringComparison.Ordinal)
                || name.StartsWith("System.Diagnostics.", StringComparison.Ordinal)))
        {
            foreach (var directory in _sharedFrameworkDirectories)
            {
                var frameworkAssembly = Path.Combine(directory, $"{name}.dll");

                if (File.Exists(frameworkAssembly))
                {
                    return LoadFromAssemblyPath(frameworkAssembly);
                }
            }
        }

        return null;
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var libraryPath = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return libraryPath is null ? IntPtr.Zero : LoadUnmanagedDllFromPath(libraryPath);
    }

    private static string[] GetSharedFrameworkDirectories(string assemblyPath)
    {
        var runtimeConfigPath = Path.ChangeExtension(assemblyPath, ".runtimeconfig.json");

        if (!File.Exists(runtimeConfigPath))
        {
            return [];
        }

        using var document = JsonDocument.Parse(File.ReadAllText(runtimeConfigPath));
        var frameworks = new List<string>();
        var options = document.RootElement.GetProperty("runtimeOptions");

        if (options.TryGetProperty("framework", out var framework))
        {
            frameworks.Add(GetFrameworkDirectory(framework));
        }

        if (options.TryGetProperty("frameworks", out var frameworkList))
        {
            frameworks.AddRange(frameworkList.EnumerateArray().Select(GetFrameworkDirectory));
        }

        return frameworks.Where(Directory.Exists).ToArray();
    }

    private static string GetFrameworkDirectory(JsonElement framework)
    {
        var name = framework.GetProperty("name").GetString()!;
        var requestedVersionText = framework.GetProperty("version").GetString()!;

        if (!Version.TryParse(requestedVersionText, out var requestedVersion))
        {
            throw new ConfigurationException(
                $"Invalid shared framework version '{requestedVersionText}' for {name} in the startup project.");
        }

        var installedFramework = InstalledFrameworks.Value
            .Where(candidate =>
                string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase)
                && candidate.Version.Major == requestedVersion.Major
                && candidate.Version.Minor == requestedVersion.Minor
                && candidate.Version >= requestedVersion)
            .MaxBy(candidate => candidate.Version);

        if (installedFramework is null)
        {
            throw new ConfigurationException(
                $"Required shared framework {name} {requestedVersion} for the startup project is not installed.");
        }

        return Path.Combine(installedFramework.Root, installedFramework.Version.ToString());
    }

    private static List<InstalledFramework> ReadInstalledFrameworks()
    {
        var output = DotnetSdk.Run(Environment.CurrentDirectory, "--list-runtimes");
        var frameworks = new List<InstalledFramework>();

        foreach (var line in output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = line.IndexOf(" [", StringComparison.Ordinal);

            if (separator <= 0 || !line.EndsWith(']'))
            {
                continue;
            }

            var parts = line[..separator].Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length == 2 && Version.TryParse(parts[1], out var version))
            {
                frameworks.Add(new InstalledFramework(parts[0], version, line[(separator + 2)..^1]));
            }
        }

        return frameworks;
    }

    private sealed record InstalledFramework(string Name, Version Version, string Root);
}
