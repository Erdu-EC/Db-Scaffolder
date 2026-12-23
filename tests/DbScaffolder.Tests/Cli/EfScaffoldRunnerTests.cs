using DbScaffolder.Cli;
using DbScaffolder.Common;
using DbScaffolder.Configuration;
using DbScaffolder.Tests.Infrastructure;
using System.Diagnostics;

namespace DbScaffolder.Tests.Cli;

[Category("Unit")]
internal sealed class EfScaffoldRunnerTests
{
    [Test]
    public async Task BuildArguments_MapsSchemaAndTableFilters_ReturnsDotnetEfArguments()
    {
        var configuration = new EfScaffoldConfiguration
        {
            Name = "API",
            ProjectPath = "src/My Infrastructure",
            StartupProject = "src/My API",
            OutputDir = "Database/Entities/Generated",
            ContextDir = "Database/Context",
            ContextName = "ApplicationDbContext",
            EntityNamespace = "MyApp.Data.Entities",
            ContextNamespace = "MyApp.Data.Context",
            Schemas = new Dictionary<string, IReadOnlyList<string>>
            {
                ["sales"] = ["Order", "OrderLine"],
                ["audit"] = []
            }
        };
        var connectionString = "Server=localhost;Database=reference;Password=secret value";

        var arguments = EfScaffoldRunner.BuildArguments(
            configuration,
            connectionString,
            "Microsoft.EntityFrameworkCore.SqlServer",
            Path.GetTempPath());

        await Assert.That(string.Join('\0', arguments)).IsEqualTo(string.Join('\0', new[]
        {
            "ef",
            "dbcontext",
            "scaffold",
            connectionString,
            "Microsoft.EntityFrameworkCore.SqlServer",
            "--project",
            Path.GetFullPath(configuration.ProjectPath, Path.GetTempPath()),
            "--startup-project",
            Path.GetFullPath(configuration.StartupProject, Path.GetTempPath()),
            "--output-dir",
            "Database/Entities/Generated",
            "--context-dir",
            "Database/Context",
            "--context",
            "ApplicationDbContext",
            "--namespace",
            "MyApp.Data.Entities",
            "--context-namespace",
            "MyApp.Data.Context",
            "--force",
            "--no-build",
            "--no-onconfiguring",
            "--table",
            "sales.Order",
            "--table",
            "sales.OrderLine",
            "--schema",
            "audit"
        }));
    }

    [Test]
    public async Task RunAsync_ExecutesEveryManifestConfiguration_ReportsFailureAndContinues()
    {
        using var directory = new TempDirectory();
        var manifestPath = directory.Write("database.manifest.json", """
            {
              "databaseEngine": "Postgres",
              "connectionString": "Host=localhost;Database=reference",
              "outputDir": "generated",
              "scaffold": [
                {
                  "name": "API A",
                  "projectPath": "src/A.Infrastructure",
                  "startupProject": "src/A.Api",
                  "outputDir": "Database/Generated",
                  "contextDir": "Database/Context",
                  "contextName": "ContextA",
                  "schemas": { "public": ["orders"] }
                },
                {
                  "name": "API B",
                  "projectPath": "src/B.Infrastructure",
                  "startupProject": "src/B.Api",
                  "outputDir": "Database/Generated",
                  "contextDir": "Database/Context",
                  "contextName": "ContextB",
                  "entityNamespace": "App.Data.Entities",
                  "contextNamespace": "App.Data.Context",
                  "schemas": { "audit": [] }
                }
              ]
            }
            """);
        var processRunner = new StubDotnetEfProcessRunner(
            new DotnetEfProcessResult(0, "A complete\n", ""),
            new DotnetEfProcessResult(1, "B output\n", "B error\n"));
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await new EfScaffoldRunner(output, error, processRunner)
            .RunAsync(manifestPath, CancellationToken.None);

        await Assert.That(exitCode).IsEqualTo((int)ExitCode.ExternalToolError);
        await Assert.That(processRunner.StartInfos).Count().IsEqualTo(2);
        await Assert.That(processRunner.StartInfos[0].FileName).IsEqualTo("dotnet");
        await Assert.That(processRunner.StartInfos[0].WorkingDirectory).IsEqualTo(directory.Path);
        await Assert.That(processRunner.StartInfos[0].ArgumentList[0]).IsEqualTo("ef");
        await Assert.That(processRunner.StartInfos[0].ArgumentList[4])
            .IsEqualTo("Npgsql.EntityFrameworkCore.PostgreSQL");
        await Assert.That(processRunner.StartInfos[0].ArgumentList)
            .DoesNotContain("--namespace");
        await Assert.That(processRunner.StartInfos[0].ArgumentList)
            .DoesNotContain("--context-namespace");
        await Assert.That(processRunner.StartInfos[1].ArgumentList)
            .Contains("--namespace");
        await Assert.That(processRunner.StartInfos[1].ArgumentList)
            .Contains("App.Data.Entities");
        await Assert.That(processRunner.StartInfos[1].ArgumentList)
            .Contains("--context-namespace");
        await Assert.That(processRunner.StartInfos[1].ArgumentList)
            .Contains("App.Data.Context");
        await Assert.That(output.ToString()).Contains("A complete");
        await Assert.That(output.ToString()).Contains("B output");
        await Assert.That(error.ToString()).Contains("B error");
        await Assert.That(error.ToString()).Contains("API B");
    }

    [Test]
    public async Task RequireScaffoldConfigurations_WithoutConfigurations_RejectsManifest()
    {
        using var directory = new TempDirectory();
        var manifestPath = directory.Write("database.manifest.json", """
            {
              "databaseEngine": "SqlServer",
              "connectionString": "Server=localhost;Database=reference",
              "outputDir": "generated"
            }
            """);
        var manifest = ManifestReader.Read(Path.GetFullPath(manifestPath));

        var exception = Assert.Throws<ConfigurationException>(
            () => ManifestValidator.RequireScaffoldConfigurations(manifest));

        await Assert.That(exception.Message).Contains("at least one entry in 'scaffold'");
    }

    private sealed class StubDotnetEfProcessRunner(params DotnetEfProcessResult[] results)
        : IDotnetEfProcessRunner
    {
        private readonly Queue<DotnetEfProcessResult> _results = new(results);

        public List<ProcessStartInfo> StartInfos { get; } = [];

        public Task<DotnetEfProcessResult> RunAsync(
            ProcessStartInfo startInfo,
            CancellationToken cancellationToken)
        {
            StartInfos.Add(startInfo);
            return Task.FromResult(_results.Dequeue());
        }
    }
}
