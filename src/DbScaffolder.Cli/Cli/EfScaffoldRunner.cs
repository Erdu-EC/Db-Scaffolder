using System.Diagnostics;
using DbScaffolder.Common;
using DbScaffolder.Configuration;

namespace DbScaffolder.Cli;

internal sealed class EfScaffoldRunner
{
    private readonly TextWriter _output;
    private readonly TextWriter _error;
    private readonly IDotnetEfProcessRunner _processRunner;
    private readonly Func<string, string?> _environment;

    public EfScaffoldRunner(
        TextWriter output,
        TextWriter error,
        IDotnetEfProcessRunner? processRunner = null,
        Func<string, string?>? environment = null)
    {
        _output = output;
        _error = error;
        _processRunner = processRunner ?? new DotnetEfProcessRunner();
        _environment = environment ?? Environment.GetEnvironmentVariable;
    }

    public async Task<int> RunAsync(string manifestPath, CancellationToken cancellationToken)
    {
        var fullManifestPath = Path.GetFullPath(manifestPath);
        var manifest = ManifestReader.Read(fullManifestPath);
        var baseDirectory = Path.GetDirectoryName(fullManifestPath)!;
        ManifestValidator.RequireDatabaseEngine(manifest);
        ManifestValidator.RequireScaffoldConfigurations(manifest);

        if (string.IsNullOrWhiteSpace(manifest.ConnectionString))
        {
            throw new ConfigurationException("The manifest must define 'connectionString'.");
        }

        var provider = manifest.DatabaseEngine.ToUpperInvariant() switch
        {
            "POSTGRES" => "Npgsql.EntityFrameworkCore.PostgreSQL",
            "SQLSERVER" => "Microsoft.EntityFrameworkCore.SqlServer",
            _ => throw new ConfigurationException("Unsupported database engine.")
        };
        var connectionStringResolver = new ConnectionStringResolver(_environment);
        var failed = false;

        foreach (var configuration in manifest.Scaffold)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var connectionString = connectionStringResolver.Resolve(
                manifest with { StartupProject = manifest.StartupProject ?? configuration.StartupProject },
                baseDirectory);
            var startInfo = CreateStartInfo(
                configuration,
                connectionString,
                provider,
                baseDirectory);

            await _output.WriteLineAsync($"Scaffolding '{configuration.Name}'...", cancellationToken);
            var result = await _processRunner.RunAsync(startInfo, cancellationToken);
            if (!string.IsNullOrEmpty(result.StandardOutput))
            {
                await _output.WriteAsync(result.StandardOutput.AsMemory(), cancellationToken);
            }

            if (!string.IsNullOrEmpty(result.StandardError))
            {
                await _error.WriteAsync(result.StandardError.AsMemory(), cancellationToken);
            }

            if (result.ExitCode == 0)
            {
                continue;
            }

            failed = true;
            await _error.WriteLineAsync(
                $"dotnet ef dbcontext scaffold failed for '{configuration.Name}' with exit code {result.ExitCode}.",
                cancellationToken);
        }

        return failed ? (int)ExitCode.ExternalToolError : (int)ExitCode.Success;
    }

    internal static IReadOnlyList<string> BuildArguments(
        EfScaffoldConfiguration configuration,
        string connectionString,
        string provider,
        string baseDirectory)
    {
        var arguments = new List<string>
        {
            "ef",
            "dbcontext",
            "scaffold",
            connectionString,
            provider,
            "--project",
            Path.GetFullPath(configuration.ProjectPath, baseDirectory),
            "--startup-project",
            Path.GetFullPath(configuration.StartupProject, baseDirectory),
            "--output-dir",
            configuration.OutputDir,
            "--context-dir",
            configuration.ContextDir,
            "--context",
            configuration.ContextName
        };

        if (configuration.EntityNamespace is not null)
        {
            arguments.Add("--namespace");
            arguments.Add(configuration.EntityNamespace);
        }

        if (configuration.ContextNamespace is not null)
        {
            arguments.Add("--context-namespace");
            arguments.Add(configuration.ContextNamespace);
        }

        arguments.AddRange([
            "--force",
            "--no-build",
            "--no-onconfiguring"]);

        foreach (var (schema, tables) in configuration.Schemas)
        {
            if (tables.Count == 0)
            {
                arguments.Add("--schema");
                arguments.Add(schema);
                continue;
            }

            foreach (var table in tables)
            {
                arguments.Add("--table");
                arguments.Add($"{schema}.{table}");
            }
        }

        return arguments;
    }

    private static ProcessStartInfo CreateStartInfo(
        EfScaffoldConfiguration configuration,
        string connectionString,
        string provider,
        string baseDirectory)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = baseDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        foreach (var argument in BuildArguments(configuration, connectionString, provider, baseDirectory))
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }
}
