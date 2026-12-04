using System.Diagnostics;
using DbScaffolder.Cli;
using DbScaffolder.Common;
using DbScaffolder.Configuration;
using DbScaffolder.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace DbScaffolder.IntegrationTests.Configuration;

[Category("Integration")]
public sealed class StartupProjectConfigurationTests
{
    [Test]
    public async Task Scaffold_ResolvesConnectionFromManifestStartupProject_UsesConfigurationStartupProjectForEf()
    {
        using var directory = new TemporaryDirectory();
        var manifestPath = Path.Combine(directory.Path, "database.manifest.json");
        var processRunner = new CapturingDotnetEfProcessRunner();
        var startupProject = System.Text.Json.JsonSerializer.Serialize(StartupProjectPath.Fixture);
        File.WriteAllText(manifestPath, $$"""
            {
              "databaseEngine": "Postgres",
              "connectionString": "Name=Fixture",
              "startupProject": {{startupProject}},
              "outputDir": "generated",
              "scaffold": [
                {
                  "name": "API",
                  "projectPath": "src/Infrastructure/Infrastructure.csproj",
                  "startupProject": "src/Api/Api.csproj",
                  "outputDir": "Generated",
                  "contextDir": "Generated",
                  "contextName": "DatabaseContext"
                }
              ]
            }
            """);

        var exitCode = await new EfScaffoldRunner(
            TextWriter.Null,
            TextWriter.Null,
            processRunner,
            NoEnvironment).RunAsync(manifestPath, CancellationToken.None);

        await Assert.That(exitCode).IsEqualTo(0);
        var arguments = processRunner.StartInfo!.ArgumentList;
        await Assert.That(arguments[3]).IsEqualTo("Server=host;Database=Fixture");
        await Assert.That(arguments[arguments.IndexOf("--startup-project") + 1])
            .IsEqualTo(Path.GetFullPath("src/Api/Api.csproj", directory.Path));
    }

    [Test]
    public async Task Load_NamedConnectionStringUsesStartupHostConfiguration_ReturnsConfiguredValue()
    {
        using var directory = new TemporaryDirectory();
        var manifestPath = WriteManifest(directory.Path, "Name=Fixture", StartupProjectPath.Fixture);

        var connectionString = ManifestLoader.Load(manifestPath, NoEnvironment).ConnectionString;

        await Assert.That(new SqlConnectionStringBuilder(connectionString).DataSource).IsEqualTo("host");
    }

    [Test]
    [NotInParallel]
    public async Task Load_NamedConnectionStringUsesStartupHostUserSecrets_ReturnsConfiguredValue()
    {
        using var directory = new TemporaryDirectory();
        var secretsDirectory = OperatingSystem.IsWindows()
            ? Path.Combine(directory.Path, "Microsoft", "UserSecrets", "DbScaffolder.StartupFixture")
            : Path.Combine(directory.Path, ".microsoft", "usersecrets", "DbScaffolder.StartupFixture");
        Directory.CreateDirectory(secretsDirectory);
        File.WriteAllText(
            Path.Combine(secretsDirectory, "secrets.json"),
            """{"ConnectionStrings":{"StartupUserSecret":"Host=secrets;Database=Fixture"}}""");
        var manifestPath = WriteManifest(directory.Path, "Name=StartupUserSecret", StartupProjectPath.Fixture);
        var previousAppData = Environment.GetEnvironmentVariable("APPDATA");
        var previousHome = Environment.GetEnvironmentVariable("HOME");
        var previousAspNetCoreEnvironment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
        var previousDotnetEnvironment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
        var previousAspNetCoreApplicationName = Environment.GetEnvironmentVariable("ASPNETCORE_APPLICATIONNAME");
        var previousDotnetApplicationName = Environment.GetEnvironmentVariable("DOTNET_APPLICATIONNAME");

        try
        {
            if (OperatingSystem.IsWindows())
            {
                Environment.SetEnvironmentVariable("APPDATA", directory.Path);
            }
            else
            {
                Environment.SetEnvironmentVariable("HOME", directory.Path);
            }

            Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Development");
            Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", "Development");
            Environment.SetEnvironmentVariable("ASPNETCORE_APPLICATIONNAME", null);
            Environment.SetEnvironmentVariable("DOTNET_APPLICATIONNAME", null);

            var connectionString = ManifestLoader.Load(manifestPath, NoEnvironment).ConnectionString;

            await Assert.That(connectionString).IsEqualTo("Host=secrets;Database=Fixture");
        }
        finally
        {
            Environment.SetEnvironmentVariable("APPDATA", previousAppData);
            Environment.SetEnvironmentVariable("HOME", previousHome);
            Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", previousAspNetCoreEnvironment);
            Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", previousDotnetEnvironment);
            Environment.SetEnvironmentVariable("ASPNETCORE_APPLICATIONNAME", previousAspNetCoreApplicationName);
            Environment.SetEnvironmentVariable("DOTNET_APPLICATIONNAME", previousDotnetApplicationName);
        }
    }

    [Test]
    public async Task Load_EnvironmentOverrideSkipsStartupProjectAndDotnetSdk_UsesEnvironmentValue()
    {
        using var directory = new TemporaryDirectory();
        var manifestPath = WriteManifest(directory.Path, "Name=Fixture", "missing.csproj");

        var connectionString = ManifestLoader.Load(
            manifestPath,
            name => name == "ConnectionStrings__Fixture" ? "Server=env;Database=E" : null).ConnectionString;

        await Assert.That(new SqlConnectionStringBuilder(connectionString).DataSource).IsEqualTo("env");
    }

    [Test]
    public async Task Load_NamedConnectionStringPrefersDirectConfigurationKey_ReturnsDirectValue()
    {
        using var directory = new TemporaryDirectory();
        var manifestPath = WriteManifest(directory.Path, "Name=DirectFixture", StartupProjectPath.Fixture);

        var connectionString = ManifestLoader.Load(manifestPath, NoEnvironment).ConnectionString;

        await Assert.That(new SqlConnectionStringBuilder(connectionString).DataSource).IsEqualTo("direct");
    }

    [Test]
    public async Task Load_MissingNamedConnectionString_ThrowsConfigurationException()
    {
        using var directory = new TemporaryDirectory();
        var manifestPath = WriteManifest(directory.Path, "Name=Nowhere", StartupProjectPath.Fixture);

        var exception = Assert.Throws<ConfigurationException>(() => ManifestLoader.Load(manifestPath, NoEnvironment));

        await Assert.That(exception.Message).Contains("Connection string 'Nowhere' was not found");
    }

    private static string WriteManifest(string directory, string connectionString, string startupProject)
    {
        var manifestPath = Path.Combine(directory, "schema.manifest.json");
        var serializedConnection = System.Text.Json.JsonSerializer.Serialize(connectionString);
        var serializedProject = System.Text.Json.JsonSerializer.Serialize(startupProject);
        File.WriteAllText(manifestPath, $$"""
            {
              "databaseEngine": "SqlServer",
              "connectionString": {{serializedConnection}},
              "startupProject": {{serializedProject}},
              "outputDir": "out",
              "databaseObjects": { "dbo": ["Fixture"] }
            }
            """);

        return manifestPath;
    }

    private static string? NoEnvironment(string name)
    {
        return null;
    }

    private sealed class CapturingDotnetEfProcessRunner : IDotnetEfProcessRunner
    {
        public ProcessStartInfo? StartInfo { get; private set; }

        public Task<DotnetEfProcessResult> RunAsync(
            ProcessStartInfo startInfo,
            CancellationToken cancellationToken)
        {
            StartInfo = startInfo;
            return Task.FromResult(new DotnetEfProcessResult(0, "", ""));
        }
    }
}
