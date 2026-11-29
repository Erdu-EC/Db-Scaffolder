using DbScaffolder.Common;
using DbScaffolder.Configuration;
using DbScaffolder.Model;
using DbScaffolder.Tests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace DbScaffolder.Tests.Configuration;

[Category("Unit")]
public sealed class ManifestLoaderTests
{
    private const string Connection = "Server=ref;Database=Ref;User Id=reader;Password=secret;TrustServerCertificate=True";

    [Test]
    public async Task Load_MinimalManifestKeepsDefaults_PreservesExpectedState()
    {
        using var directory = new TempDirectory();
        var path = directory.Write("db/schema.manifest.json", $$"""
            {
              // comentarios y comas finales permitidos
              "databaseEngine": "SqlServer",
              "connectionString": "{{Connection}}",
              "outputDir": "schema",
              "databaseObjects": { "GL": ["Journal"], "Core": ["SystemUserView"] },
            }
            """);

        var settings = ManifestLoader.Load(path);

        await Assert.That(settings.OutputDirectory).IsEqualTo(Path.Combine(directory.Path, "db", "schema"));
        await Assert.That(settings.Resolution.Roots)
            .IsEquivalentTo([new ObjectName("GL", "Journal"), new ObjectName("Core", "SystemUserView")]);
        await Assert.That(settings.Resolution.Exclude).IsEmpty();
        await Assert.That(settings.Resolution.IncludeTriggers).IsTrue();
        await Assert.That(settings.Resolution.FollowForeignKeys).IsFalse();
    }

    [Test]
    public async Task Load_ExcludeDatabaseObjectsIsGroupedBySchemaAndMergesSchemasIgnoringCase_ReturnsExpectedResult()
    {
        using var directory = new TempDirectory();
        var path = directory.Write("m.json", Manifest(
            $"\"{Connection}\"",
            "\"excludeDatabaseObjects\": { \"Core\": [\"Branch\", \"Entity\"], \"core\": [\"Period\"], \"GL\": [\"Account\"] },"));

        var settings = ManifestLoader.Load(path);

        await Assert.That(settings.Resolution.Exclude).IsEquivalentTo([
            new ObjectName("Core", "Branch"),
            new ObjectName("Core", "Entity"),
            new ObjectName("core", "Period"),
            new ObjectName("GL", "Account")
        ]);
    }

    [Test]
    public async Task Load_PreservesProviderSpecificConnectionString_ReturnsExpectedResult()
    {
        using var directory = new TempDirectory();
        var path = directory.Write("m.json", Manifest($"\"{Connection}\""));

        var settings = ManifestLoader.Load(path, NoEnvironment);

        await Assert.That(settings.ConnectionString).IsEqualTo(Connection);
        await Assert.That(settings.DatabaseEngine).IsEqualTo("SqlServer");
    }

    [Test]
    public async Task Load_UsesPostgresEngineFromManifest_ReturnsExpectedResult()
    {
        using var directory = new TempDirectory();
        var path = directory.Write("m.json", $$"""
            {
              "databaseEngine": "Postgres",
              "connectionString": "Host=localhost;Database=reference",
              "outputDir": "out",
              "databaseObjects": { "public": ["journal"] }
            }
            """);

        var settings = ManifestLoader.Load(path, NoEnvironment);

        await Assert.That(settings.DatabaseEngine).IsEqualTo("Postgres");
    }

    [Test]
    public async Task Load_NamedConnectionStringComesFromTheLastAppSettingsThatDefinesIt_ReturnsExpectedResult()
    {
        using var directory = new TempDirectory();
        directory.Write("web/appsettings.json", """
            {
              "connectionStrings": { "defaultconnection": "Server=base;Database=Base;Integrated Security=True", },
            }
            """);
        directory.Write("web/appsettings.Local.json", """
            { "ConnectionStrings": { "DefaultConnection": "Server=local;Database=Local;Integrated Security=True" } }
            """);
        var path = directory.Write("m.json", Manifest(
            "\"Name=DefaultConnection\"",
            "\"appSettings\": [\"web/appsettings.json\", \"web/appsettings.Local.json\", \"web/appsettings.Missing.json\"],"));

        var builder = new SqlConnectionStringBuilder(ManifestLoader.Load(path, NoEnvironment).ConnectionString);

        await Assert.That(builder.DataSource).IsEqualTo("local");
    }

    [Test]
    public async Task Load_EnvironmentVariableOverridesAppSettings_ReturnsExpectedResult()
    {
        using var directory = new TempDirectory();
        directory.Write("appsettings.json", """{ "ConnectionStrings": { "Ref": "Server=file;Database=F" } }""");
        var path = directory.Write("m.json", Manifest("\"Name=Ref\"", "\"appSettings\": [\"appsettings.json\"],"));

        var builder = new SqlConnectionStringBuilder(
            ManifestLoader.Load(path, name => name == "ConnectionStrings__Ref" ? "Server=env;Database=E" : null).ConnectionString);

        await Assert.That(builder.DataSource).IsEqualTo("env");
    }

    [Test]
    public async Task Load_MissingNamedConnectionStringFails_ThrowsOrReportsExpectedFailure()
    {
        using var directory = new TempDirectory();
        var path = directory.Write("m.json", Manifest("\"Name=Nowhere\"", "\"appSettings\": [\"appsettings.json\"],"));

        var exception = Assert.Throws<ConfigurationException>(() => ManifestLoader.Load(path, NoEnvironment));

        await Assert.That(exception.Message).Contains("Connection string 'Nowhere' not found");
    }

    [Test]
    public async Task Load_ScaffoldConfigEntitiesBecomeDatabaseObjects_ReturnsExpectedResult()
    {
        using var directory = new TempDirectory();
        directory.Write("scaffold.config.json", """
            [
              { "name": "Database", "schemas": { "GL": ["AuditSchedule", "AuditScheduleView"], "Core": ["SystemUser"] } }
            ]
            """);
        var path = directory.Write("m.json", Manifest($"\"{Connection}\"", "\"scaffoldConfig\": \"scaffold.config.json\","));

        var settings = ManifestLoader.Load(path);

        await Assert.That(settings.Resolution.Roots).IsEquivalentTo([
            new ObjectName("GL", "Journal"),
            new ObjectName("GL", "AuditSchedule"),
            new ObjectName("GL", "AuditScheduleView"),
            new ObjectName("Core", "SystemUser")
        ]);
    }

    [Test]
    public async Task Load_RepeatedDatabaseObjectsCountOnceIgnoringCase_PreservesExpectedState()
    {
        using var directory = new TempDirectory();
        directory.Write("scaffold.config.json", """{ "schemas": { "GL": ["Journal", "Journal"] } }""");
        var path = directory.Write("m.json", $$"""
            {
              "databaseEngine": "SqlServer",
              "connectionString": "{{Connection}}",
              "outputDir": "out",
              "scaffoldConfig": "scaffold.config.json",
              "databaseObjects": { "gl": ["journal"], "GL": ["Journal"] }
            }
            """);

        var settings = ManifestLoader.Load(path);

        await Assert.That(settings.Resolution.Roots.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Load_ScaffoldConfigAloneIsEnough_ReturnsExpectedResult()
    {
        using var directory = new TempDirectory();
        directory.Write("scaffold.config.json", """{ "schemas": { "GL": ["Journal"] } }""");
        var path = directory.Write("m.json", $$"""
            { "databaseEngine": "SqlServer", "connectionString": "{{Connection}}", "outputDir": "out", "scaffoldConfig": "scaffold.config.json" }
            """);

        var settings = ManifestLoader.Load(path);

        await Assert.That(settings.Resolution.Roots).IsEquivalentTo([new ObjectName("GL", "Journal")]);
    }

    [Test]
    public async Task Load_SeedTablesAreAlsoDeclaredObjectsAndCountOnce_ProducesExpectedResult()
    {
        using var directory = new TempDirectory();
        var path = directory.Write("m.json", $$"""
            {
              "connectionString": "{{Connection}}",
              "databaseEngine": "SqlServer",
              "outputDir": "out",
              "databaseObjects": { "Core": ["Setup"] },
              "seedData": { "Core": ["setup", "Currency"], "GL": ["Status"] }
            }
            """);

        var settings = ManifestLoader.Load(path);

        await Assert.That(settings.SeedTables).IsEquivalentTo([
            new ObjectName("Core", "setup"),
            new ObjectName("Core", "Currency"),
            new ObjectName("GL", "Status")
        ]);
        await Assert.That(settings.Resolution.Roots.Count).IsEqualTo(3);
    }

    [Test]
    public async Task Load_OutputDirContainsTheSchemaAndSeedsFolders_ProducesExpectedResult()
    {
        using var directory = new TempDirectory();
        var path = directory.Write("db/m.json", $$"""
            { "databaseEngine": "SqlServer", "connectionString": "{{Connection}}", "outputDir": "generated", "seedData": { "Core": ["Currency"] } }
            """);

        var settings = ManifestLoader.Load(path);

        await Assert.That(settings.OutputDirectory).IsEqualTo(Path.Combine(directory.Path, "db", "generated"));
        await Assert.That(settings.SchemaOutputDirectory).IsEqualTo(Path.Combine(directory.Path, "db", "generated", "schema"));
        await Assert.That(settings.SeedOutputDirectory).IsEqualTo(Path.Combine(directory.Path, "db", "generated", "seeds"));
    }

    [Test]
    public async Task Load_SeedsAloneAreEnough_ProducesExpectedResult()
    {
        using var directory = new TempDirectory();
        var path = directory.Write("m.json", $$"""
            { "databaseEngine": "SqlServer", "connectionString": "{{Connection}}", "outputDir": "out", "seedData": { "Core": ["Currency"] } }
            """);

        var settings = ManifestLoader.Load(path);

        await Assert.That(settings.Resolution.Roots).IsEquivalentTo([new ObjectName("Core", "Currency")]);
    }

    [Test]
    public async Task Load_WithoutSeedsThereAreNoSeedTables_ThrowsOrReportsExpectedFailure()
    {
        using var directory = new TempDirectory();
        var path = directory.Write("m.json", Manifest($"\"{Connection}\""));

        await Assert.That(ManifestLoader.Load(path, NoEnvironment).SeedTables!).IsEmpty();
    }

    [Test]
    public async Task Load_MissingScaffoldConfigFails_ThrowsOrReportsExpectedFailure()
    {
        using var directory = new TempDirectory();
        var path = directory.Write("m.json", Manifest($"\"{Connection}\"", "\"scaffoldConfig\": \"nope.json\","));

        var exception = Assert.Throws<ConfigurationException>(() => ManifestLoader.Load(path, NoEnvironment));

        await Assert.That(exception.Message).Contains("Scaffold config not found");
    }

    [Test]
    [Arguments("""{ "schemas": { "": ["Journal"] } }""", "'schemas' has an empty schema name")]
    [Arguments("""{ "schemas": { "GL": null } }""", "'schemas.GL' must be a list")]
    [Arguments("""{ "schemas": { "GL": [" "] } }""", "'schemas.GL' must contain non-empty entity names")]
    [Arguments("""{ "schemas": { "GL": [null] } }""", "'schemas.GL' must contain non-empty entity names")]
    [Arguments("""{ "schemas": [] }""", "'schemas' must be an object")]
    [Arguments("""[null]""", "each context must be an object")]
    [Arguments("""null""", "expected an object or array of contexts")]
    public async Task Load_RejectsInvalidScaffoldConfig_ThrowsOrReportsExpectedFailure(string config, string expectedMessage)
    {
        using var directory = new TempDirectory();
        directory.Write("scaffold.config.json", config);
        var path = directory.Write("m.json", Manifest(
            $"\"{Connection}\"",
            "\"scaffoldConfig\": \"scaffold.config.json\","));

        var exception = Assert.Throws<ConfigurationException>(() => ManifestLoader.Load(path, NoEnvironment));

        await Assert.That(exception.Message).Contains(expectedMessage);
    }

    [Test]
    public async Task Load_RejectsUnknownDatabaseEngine_ThrowsOrReportsExpectedFailure()
    {
        using var directory = new TempDirectory();
        var json = Manifest($"\"{Connection}\"").Replace(
            "\"databaseEngine\": \"SqlServer\"",
            "\"databaseEngine\": \"Oracle\"",
            StringComparison.Ordinal);
        var path = directory.Write("m.json", json);

        var exception = Assert.Throws<ConfigurationException>(() => ManifestLoader.Load(path, NoEnvironment));

        await Assert.That(exception.Message).Contains("'databaseEngine' as 'SqlServer' or 'Postgres'");
    }

    [Test]
    [Arguments("\"databaseObjects\": { \"GL\": [\"\"] },", "'databaseObjects.GL' has an empty object name")]
    [Arguments("\"databaseObjects\": { \"\": [\"Journal\"] },", "schema with an empty name")]
    [Arguments("\"databaseObjects\": { \"GL\": null },", "'databaseObjects.GL' must be a list")]
    [Arguments("\"databaseObjects\": {},", "at least one object")]
    [Arguments("\"excludeDatabaseObjects\": { \"GL\": [\" \"] },", "'excludeDatabaseObjects.GL' has an empty object name")]
    [Arguments("\"excludeDatabaseObjects\": { \"GL\": null },", "'excludeDatabaseObjects.GL' must be a list")]
    [Arguments("\"seedData\": { \"GL\": [\"\"] },", "'seedData.GL' has an empty object name")]
    [Arguments("\"seedData\": { \"GL\": null },", "'seedData.GL' must be a list")]
    [Arguments("\"appSettings\": null,", "'appSettings' must be a list")]
    [Arguments("\"appSettings\": [\" \"],", "'appSettings' cannot contain an empty file path")]
    [Arguments("\"databaseObjects\": null,", "'databaseObjects' must be an object")]
    [Arguments("\"unknownOption\": true,", "Invalid manifest")]
    public async Task Load_RejectsInvalidManifests(string fragment, string expectedMessage)
    {
        using var directory = new TempDirectory();
        var json = $$"""{ {{fragment}} "databaseEngine": "SqlServer", "connectionString": "{{Connection}}", "outputDir": "out" }""";

        if (!fragment.Contains("databaseObjects"))
        {
            json = string.Concat("{ \"databaseObjects\": { \"GL\": [\"Journal\"] }, ", json.AsSpan(2));
        }

        var path = directory.Write("m.json", json);

        var exception = Assert.Throws<ConfigurationException>(() => ManifestLoader.Load(path, NoEnvironment));

        await Assert.That(exception.Message).Contains(expectedMessage);
    }

    private static string? NoEnvironment(string name)
    {
        return null;
    }

    private static string Manifest(string connectionString, string extra = "")
    {
        return $$"""{ {{extra}} "databaseEngine": "SqlServer", "connectionString": {{connectionString}}, "outputDir": "out", "databaseObjects": { "GL": ["Journal"] } }""";
    }
}
