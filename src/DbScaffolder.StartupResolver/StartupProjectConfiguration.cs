using System.Reflection;
using DbScaffolder.Common;

namespace DbScaffolder.Configuration;

internal static class StartupProjectConfiguration
{
    public static string Resolve(string projectPath, string key)
    {
        projectPath = Path.GetFullPath(projectPath);

        if (!File.Exists(projectPath))
        {
            throw new ConfigurationException($"Startup project not found: {projectPath}");
        }

        if (!string.Equals(Path.GetExtension(projectPath), ".csproj", StringComparison.OrdinalIgnoreCase))
        {
            throw new ConfigurationException($"Startup project must be a .csproj file: {projectPath}");
        }

        var projectDirectory = Path.GetDirectoryName(projectPath)!;
        var assemblyPath = BuildStartupProject(projectPath, projectDirectory);
        var loadContext = new StartupProjectLoadContext(assemblyPath);

        try
        {
            var startupAssembly = loadContext.LoadFromAssemblyPath(assemblyPath);
            var previousDirectory = Environment.CurrentDirectory;
            var previousAspNetCoreEnvironment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
            var previousDotnetEnvironment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
            var previousAspNetCoreApplicationName = Environment.GetEnvironmentVariable("ASPNETCORE_APPLICATIONNAME");
            var previousDotnetApplicationName = Environment.GetEnvironmentVariable("DOTNET_APPLICATIONNAME");
            var applicationName = previousDotnetApplicationName
                ?? previousAspNetCoreApplicationName
                ?? startupAssembly.GetName().Name
                ?? throw new ConfigurationException($"Could not determine application name for {projectPath}.");

            try
            {
                var environmentName = previousAspNetCoreEnvironment
                    ?? previousDotnetEnvironment
                    ?? "Development";

                if (previousAspNetCoreEnvironment is null)
                {
                    Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", environmentName);
                }

                if (previousDotnetEnvironment is null)
                {
                    Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", environmentName);
                }

                if (previousAspNetCoreApplicationName is null)
                {
                    Environment.SetEnvironmentVariable("ASPNETCORE_APPLICATIONNAME", applicationName);
                }

                if (previousDotnetApplicationName is null)
                {
                    Environment.SetEnvironmentVariable("DOTNET_APPLICATIONNAME", applicationName);
                }

                Environment.CurrentDirectory = projectDirectory;
                var services = StartupHostFactory.CreateServiceProvider(startupAssembly);

                try
                {
                    var configurationAssembly = loadContext.LoadFromAssemblyName(
                        new AssemblyName("Microsoft.Extensions.Configuration.Abstractions"));
                    var configurationType = configurationAssembly.GetType(
                        "Microsoft.Extensions.Configuration.IConfiguration")
                        ?? throw new ConfigurationException(
                            $"Could not load IConfiguration from startup project {projectPath}.");
                    var configuration = services.GetService(configurationType)
                        ?? throw new ConfigurationException(
                            $"The startup project {projectPath} did not register IConfiguration.");
                    var indexer = configurationType.GetProperty("Item", [typeof(string)])
                        ?? throw new ConfigurationException(
                            $"IConfiguration from startup project {projectPath} has no string indexer.");
                    return (string?)indexer.GetValue(configuration, [key])
                        ?? (string?)indexer.GetValue(configuration, [$"ConnectionStrings:{key}"])
                        ?? throw new ConfigurationException(
                            $"Connection string '{key}' was not found in startup project configuration {projectPath}.");
                }
                finally
                {
                    (services as IDisposable)?.Dispose();
                }
            }
            finally
            {
                Environment.CurrentDirectory = previousDirectory;
                Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", previousAspNetCoreEnvironment);
                Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", previousDotnetEnvironment);
                Environment.SetEnvironmentVariable("ASPNETCORE_APPLICATIONNAME", previousAspNetCoreApplicationName);
                Environment.SetEnvironmentVariable("DOTNET_APPLICATIONNAME", previousDotnetApplicationName);
            }
        }
        catch (ConfigurationException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new ConfigurationException(
                $"Could not resolve connection string '{key}' from startup project {projectPath}: {exception.Message}",
                exception);
        }
        finally
        {
            loadContext.Unload();
        }
    }

    private static string BuildStartupProject(string projectPath, string projectDirectory)
    {
        DotnetSdk.Run(projectDirectory, "build", projectPath, "--nologo", "--verbosity", "quiet");
        var targetPath = DotnetSdk.Run(
            projectDirectory,
            "msbuild",
            projectPath,
            "-getProperty:TargetPath",
            "-nologo",
            "-verbosity:quiet").Trim();

        if (string.IsNullOrWhiteSpace(targetPath))
        {
            throw new ConfigurationException($"Could not determine output assembly for startup project {projectPath}.");
        }

        var assemblyPath = Path.GetFullPath(targetPath, projectDirectory);

        if (!File.Exists(assemblyPath))
        {
            throw new ConfigurationException(
                $"Startup project build succeeded, but its output assembly was not found: {assemblyPath}");
        }

        return assemblyPath;
    }
}
