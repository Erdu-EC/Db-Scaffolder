using DbScaffolder.Common;
using DbScaffolder.Model;
using DbScaffolder.Planning;
using DbScaffolder.Scripting;

namespace DbScaffolder;

internal interface IReferenceDatabase : IAsyncDisposable
{
    string DatabaseName { get; }
    string DataSource { get; }
    Task<DatabaseCatalog> ReadCatalogAsync(CancellationToken cancellationToken);
    Task<CatalogDetails> ReadDefinitionsAsync(
        DatabaseCatalog catalog,
        IReadOnlyList<DbObject> objects,
        Diagnostics diagnostics,
        CancellationToken cancellationToken);
    Task<long> CountRowsAsync(ObjectName table, CancellationToken cancellationToken);
    Task<SeedTableData> ReadSeedRowsAsync(
        DbObject table,
        TableDefinition definition,
        Diagnostics diagnostics,
        CancellationToken cancellationToken);
}

internal interface IDatabaseProvider
{
    Task<IReferenceDatabase> OpenAsync(string connectionString, CancellationToken cancellationToken);
    SeedScript WriteSeed(SeedTableData data, Diagnostics diagnostics);
    GenerationResult Generate(
        ScaffoldPlan plan,
        CatalogDetails details,
        DatabaseCatalog catalog,
        Diagnostics diagnostics,
        IReadOnlyList<SeedScript> seeds);
}
