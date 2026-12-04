using DbScaffolder.Common;
using DbScaffolder.Configuration;
using DbScaffolder.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace DbScaffolder.IntegrationTests.Configuration;

[Category("Integration")]
public sealed class StartupProjectConfigurationTests
{
    [Test]
    public async Task Load_NamedConnectionStringUsesStartupHostConfiguration_ReturnsConfiguredValue()
    {
        using var directory = new TemporaryDirectory();
        var manifestPath = WriteManifest(directory.Path, "Name=Fixture", StartupProjectPath.Fixture);

        var connectionString = ManifestLoader.Load(manifestPath, NoEnvironment).ConnectionString;

        await Assert.That(new SqlConnectionStringBuilder(connectionString).DataSource).IsEqualTo("host");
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
}
