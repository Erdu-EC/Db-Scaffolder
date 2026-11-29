using DbScaffolder.Common;
using DbScaffolder.Model;
using DbScaffolder.Planning;
using DbScaffolder.Scripting;

namespace DbScaffolder.Postgres;

internal sealed class PostgresProvider : IDatabaseProvider
{
    public async Task<IReferenceDatabase> OpenAsync(string connectionString, CancellationToken cancellationToken)
    {
        return await ReferenceDatabase.OpenAsync(connectionString, cancellationToken);
    }

    public GenerationResult Generate(
        ScaffoldPlan plan,
        CatalogDetails details,
        DatabaseCatalog catalog,
        Diagnostics diagnostics,
        IReadOnlyList<SeedScript> seeds)
    {
        return PostgresScriptGenerator.Generate(plan, details, catalog, seeds);
    }

    public SeedScript WriteSeed(SeedTableData data, Diagnostics diagnostics)
    {
        return PostgresSeedScriptWriter.Write(data, diagnostics);
    }
}
