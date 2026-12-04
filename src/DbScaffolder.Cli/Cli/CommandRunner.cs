using DbScaffolder.Application;
using DbScaffolder.Cli.Reporting;
using DbScaffolder.Common;
using DbScaffolder.Configuration;
using DbScaffolder.Postgres;
using DbScaffolder.SqlServer;

namespace DbScaffolder.Cli;

/// <summary>
/// Despacha los comandos de la CLI a sus flujos independientes.
/// </summary>
internal sealed class CommandRunner
{
    private readonly TextWriter _output;
    private readonly TextWriter _error;
    private readonly PlanReport _planReport;
    private readonly SyncReport _syncReport;
    private readonly DiagnosticsWriter _diagnosticsWriter;

    public CommandRunner(
        TextWriter output,
        TextWriter error,
        ConsoleStyle? outputStyle = null,
        ConsoleStyle? errorStyle = null)
    {
        _output = output;
        _error = error;
        _planReport = new PlanReport(output);
        _syncReport = new SyncReport(output, outputStyle ?? ConsoleStyle.None);
        _diagnosticsWriter = new DiagnosticsWriter(error, errorStyle ?? ConsoleStyle.None);
    }

    /// <exception cref="ConfigurationException">Manifiesto o configuración inválidos (código 2).</exception>
    /// <exception cref="DatabaseException">Error de la base de referencia (código 3).</exception>
    public async Task<int> RunAsync(CommandLine commandLine, CancellationToken cancellationToken)
    {
        return commandLine.Command switch
        {
            Command.Plan => await RunPlanAsync(commandLine.ManifestPath, cancellationToken),
            Command.Check => await RunCheckAsync(commandLine.ManifestPath, cancellationToken),
            Command.Extract => await RunExtractAsync(commandLine.ManifestPath, cancellationToken),
            Command.Scaffold => await new EfScaffoldRunner(_output, _error)
                .RunAsync(commandLine.ManifestPath, cancellationToken),
            Command.Sync => await RunSyncAsync(commandLine.ManifestPath, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(commandLine), commandLine.Command, "Unknown command.")
        };
    }

    private async Task<int> RunPlanAsync(string manifestPath, CancellationToken cancellationToken)
    {
        var (_, pipeline) = CreatePipeline(manifestPath);
        var outcome = await pipeline.PlanAsync(cancellationToken);
        _planReport.WriteHeader(outcome);
        _planReport.WriteSummary(outcome.Plan);
        _planReport.WritePlan(outcome.Plan, outcome.Catalog);
        _planReport.WriteSeedPlan(outcome.SeedCounts);
        _diagnosticsWriter.WriteWarnings(outcome.Diagnostics);
        return (int)ExitCode.Success;
    }

    private async Task<int> RunCheckAsync(string manifestPath, CancellationToken cancellationToken)
    {
        var (settings, pipeline) = CreatePipeline(manifestPath);
        var outcome = await pipeline.GenerateAsync(cancellationToken);
        WriteGenerationReport(outcome);
        return ReportCheck(outcome, settings);
    }

    private async Task<int> RunExtractAsync(string manifestPath, CancellationToken cancellationToken)
    {
        var (_, pipeline) = CreatePipeline(manifestPath);
        var outcome = await pipeline.GenerateAsync(cancellationToken);
        WriteGenerationReport(outcome);
        ScaffoldPipeline.Apply(outcome);

        foreach (var compared in outcome.Targets)
        {
            _syncReport.WriteWritten(compared);
        }

        return (int)ExitCode.Success;
    }

    private async Task<int> RunSyncAsync(string manifestPath, CancellationToken cancellationToken)
    {
        await _output.WriteLineAsync("Step 1/2: Regenerating EF Core entities and DbContexts.", cancellationToken);
        var scaffoldExitCode = await new EfScaffoldRunner(_output, _error)
            .RunAsync(manifestPath, cancellationToken);

        if (scaffoldExitCode != (int)ExitCode.Success)
        {
            await _error.WriteLineAsync(
                "DDL and seed scripts were not updated because EF Core scaffolding failed.",
                cancellationToken);
            return scaffoldExitCode;
        }

        await _output.WriteLineAsync("Step 2/2: Generating and synchronizing DDL and seed scripts.", cancellationToken);
        return await RunExtractAsync(manifestPath, cancellationToken);
    }

    private static (ScaffoldSettings Settings, ScaffoldPipeline Pipeline) CreatePipeline(string manifestPath)
    {
        var settings = ManifestLoader.Load(manifestPath);
        IDatabaseProvider provider = settings.DatabaseEngine.ToUpperInvariant() switch
        {
            "POSTGRES" => new PostgresProvider(),
            "SQLSERVER" => new SqlServerProvider(),
            _ => throw new ConfigurationException("Unsupported database engine.")
        };
        return (settings, new ScaffoldPipeline(settings, provider));
    }

    private void WriteGenerationReport(GenerateOutcome outcome)
    {
        _planReport.WriteHeader(outcome.Plan);
        _planReport.WriteSummary(outcome.Plan.Plan);
        _diagnosticsWriter.WriteWarnings(outcome.Diagnostics);
        _planReport.WriteSeedSummary(outcome.Seeds);
        _planReport.WriteOmittedForeignKeysNotice(outcome.Plan.Plan);

        foreach (var compared in outcome.Targets)
        {
            _diagnosticsWriter.WriteUnmanaged(compared.Changes.Unmanaged, compared.Target.Directory);
        }
    }

    private int ReportCheck(GenerateOutcome outcome, ScaffoldSettings settings)
    {
        var differing = outcome.Targets.Where(compared => compared.Changes.HasChanges).ToList();

        if (differing.Count == 0)
        {
            _syncReport.WriteUpToDate(outcome.Generation.Count, settings.OutputDirectory);
            return (int)ExitCode.Success;
        }

        foreach (var compared in differing)
        {
            _syncReport.WriteDifferences(compared);
        }

        return (int)ExitCode.DifferencesFound;
    }
}
