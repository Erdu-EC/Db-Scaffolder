using DbScaffolder.Common;
using DbScaffolder.Configuration;
using DbScaffolder.Model;
using DbScaffolder.Output;
using DbScaffolder.Planning;
using DbScaffolder.Scripting;

namespace DbScaffolder.Application;

internal sealed record SeedTableCount(DbObject Table, long Rows);

/// <summary>
/// Resultado de planificar: qué se generaría y por qué. <see cref="SeedCounts"/> sigue el orden de inserción.
/// </summary>
internal sealed record PlanOutcome(
    string DatabaseName,
    string DataSource,
    DatabaseCatalog Catalog,
    ScaffoldPlan Plan,
    IReadOnlyList<SeedTableCount> SeedCounts,
    Diagnostics Diagnostics);

internal sealed record SeedSummary(int Tables, int Rows, int TablesWithRows);

/// <summary>
/// Resultado de generar: los scripts y cada carpeta de salida comparada con el disco. No escribe nada;
/// <see cref="ScaffoldPipeline.Apply"/> lo hace.
/// </summary>
internal sealed record GenerateOutcome(
    PlanOutcome Plan,
    GenerationResult Generation,
    SeedSummary Seeds,
    IReadOnlyList<ComparedTarget> Targets,
    Diagnostics Diagnostics);

/// <summary>
/// Cargar, leer, planificar, generar y comparar. No imprime: devuelve resultados que reportan los
/// <c>Cli/Reporting</c>, y quien llama decide si aplicar los cambios (<c>extract</c>) o no (<c>check</c>).
/// </summary>
internal sealed class ScaffoldPipeline
{
    private readonly ScaffoldSettings _settings;
    private readonly IDatabaseProvider _provider;

    public ScaffoldPipeline(ScaffoldSettings settings, IDatabaseProvider provider)
    {
        _settings = settings;
        _provider = provider;
    }

    /// <exception cref="ConfigurationException">Objetos o semillas declarados inválidos (código 2).</exception>
    /// <exception cref="DatabaseException">Error de la base de referencia (código 3).</exception>
    public async Task<PlanOutcome> PlanAsync(CancellationToken cancellationToken)
    {
        await using var database = await _provider.OpenAsync(_settings.ConnectionString, cancellationToken);
        var outcome = await ReadPlanAsync(database, cancellationToken);
        var counts = new List<SeedTableCount>();

        foreach (var table in outcome.Plan.SeedTables)
        {
            counts.Add(new SeedTableCount(table, await database.CountRowsAsync(table.Name, cancellationToken)));
        }

        return outcome with { SeedCounts = counts };
    }

    /// <exception cref="ConfigurationException">Objetos o semillas declarados inválidos (código 2).</exception>
    /// <exception cref="DatabaseException">Error de la base de referencia (código 3).</exception>
    public async Task<GenerateOutcome> GenerateAsync(CancellationToken cancellationToken)
    {
        await using var database = await _provider.OpenAsync(_settings.ConnectionString, cancellationToken);
        var outcome = await ReadPlanAsync(database, cancellationToken);
        var diagnostics = outcome.Diagnostics;
        var plan = outcome.Plan;
        var details = await database.ReadDefinitionsAsync(outcome.Catalog, plan.Ordered, diagnostics, cancellationToken);

        // Los avisos de lectura de semillas se informan después de los de generación, aunque se lean antes.
        var seedDiagnostics = new Diagnostics();
        var seeds = new List<SeedScript>();

        foreach (var table in plan.SeedTables)
        {
            var data = await database.ReadSeedRowsAsync(table, details.Tables[table.Id], seedDiagnostics, cancellationToken);
            seeds.Add(_provider.WriteSeed(data, seedDiagnostics));
        }

        var generation = _provider.Generate(plan, details, outcome.Catalog, diagnostics, seeds);
        diagnostics.AddRange(seedDiagnostics);

        var summary = new SeedSummary(seeds.Count, seeds.Sum(seed => seed.RowCount), seeds.Count(seed => seed.RowCount > 0));

        var targets = new[]
        {
            new OutputTarget(_settings.SchemaOutputDirectory, generation.SchemaScripts),
            new OutputTarget(_settings.SeedOutputDirectory, generation.SeedScripts)
        };
        var compared = targets
            .Select(target => new ComparedTarget(target, OutputSynchronizer.Compare(target.Directory, target.Scripts)))
            .ToList();

        return new GenerateOutcome(outcome, generation, summary, compared, diagnostics);
    }

    /// <summary>
    /// Escribe en disco los cambios de cada carpeta (agrega, actualiza y borra solo archivos generados).
    /// </summary>
    public static void Apply(GenerateOutcome outcome)
    {
        foreach (var compared in outcome.Targets)
        {
            OutputSynchronizer.Apply(compared.Target.Directory, compared.Target.Scripts, compared.Changes);
        }
    }

    private async Task<PlanOutcome> ReadPlanAsync(IReferenceDatabase database, CancellationToken cancellationToken)
    {
        var catalog = await database.ReadCatalogAsync(cancellationToken);
        var diagnostics = new Diagnostics();
        var plan = ScaffoldPlanner.Create(catalog, _settings.Resolution, _settings.SeedTables ?? [], diagnostics);
        return new PlanOutcome(catalog.DatabaseName, database.DataSource, catalog, plan, [], diagnostics);
    }
}
