using DbScaffolder.Application;
using DbScaffolder.Cli.Reporting;
using DbScaffolder.Common;
using DbScaffolder.Configuration;
using DbScaffolder.Postgres;
using DbScaffolder.SqlServer;

namespace DbScaffolder.Cli;

/// <summary>
/// Despacha cada comando al <see cref="ScaffoldPipeline"/> y reporta su resultado, en este orden de salida:
/// base de referencia y resumen, avisos, datos semilla y claves omitidas, archivos ajenos, y por último el
/// resultado de <c>check</c> o <c>extract</c>.
/// </summary>
internal sealed class ScaffoldRunner
{
    private readonly PlanReport _planReport;
    private readonly SyncReport _syncReport;
    private readonly DiagnosticsWriter _diagnosticsWriter;

    public ScaffoldRunner(
        TextWriter output,
        TextWriter error,
        ConsoleStyle? outputStyle = null,
        ConsoleStyle? errorStyle = null)
    {
        _planReport = new PlanReport(output);
        _syncReport = new SyncReport(output, outputStyle ?? ConsoleStyle.None);
        _diagnosticsWriter = new DiagnosticsWriter(error, errorStyle ?? ConsoleStyle.None);
    }

    /// <exception cref="ConfigurationException">Manifiesto o configuración inválidos (código 2).</exception>
    /// <exception cref="DatabaseException">Error de la base de referencia (código 3).</exception>
    public async Task<int> RunAsync(CommandLine commandLine, CancellationToken cancellationToken)
    {
        var settings = ManifestLoader.Load(commandLine.ManifestPath);
        IDatabaseProvider provider = settings.DatabaseEngine.ToUpperInvariant() switch
        {
            "POSTGRES" => new PostgresProvider(),
            "SQLSERVER" => new SqlServerProvider(),
            _ => throw new ConfigurationException("Unsupported database engine.")
        };
        var pipeline = new ScaffoldPipeline(settings, provider);

        if (commandLine.Command == Command.Plan)
        {
            return await RunPlanAsync(pipeline, cancellationToken);
        }

        var outcome = await pipeline.GenerateAsync(cancellationToken);
        _planReport.WriteHeader(outcome.Plan);
        _planReport.WriteSummary(outcome.Plan.Plan);
        _diagnosticsWriter.WriteWarnings(outcome.Diagnostics);
        _planReport.WriteSeedSummary(outcome.Seeds);
        _planReport.WriteOmittedForeignKeysNotice(outcome.Plan.Plan);

        foreach (var compared in outcome.Targets)
        {
            _diagnosticsWriter.WriteUnmanaged(compared.Changes.Unmanaged, compared.Target.Directory);
        }

        if (commandLine.Command == Command.Check)
        {
            return ReportCheck(outcome, settings);
        }

        ScaffoldPipeline.Apply(outcome);

        foreach (var compared in outcome.Targets)
        {
            _syncReport.WriteWritten(compared);
        }

        return (int)ExitCode.Success;
    }

    private async Task<int> RunPlanAsync(ScaffoldPipeline pipeline, CancellationToken cancellationToken)
    {
        var outcome = await pipeline.PlanAsync(cancellationToken);
        _planReport.WriteHeader(outcome);
        _planReport.WriteSummary(outcome.Plan);
        _planReport.WritePlan(outcome.Plan, outcome.Catalog);
        _planReport.WriteSeedPlan(outcome.SeedCounts);
        _diagnosticsWriter.WriteWarnings(outcome.Diagnostics);
        return (int)ExitCode.Success;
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
