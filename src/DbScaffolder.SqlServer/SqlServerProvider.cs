using DbScaffolder.Scripting;
using DbScaffolder.Common;
using DbScaffolder.Model;
using DbScaffolder.Planning;
using Microsoft.Data.SqlClient;

namespace DbScaffolder.SqlServer;

internal sealed class SqlServerProvider : IDatabaseProvider
{
    public async Task<IReferenceDatabase> OpenAsync(string connectionString, CancellationToken cancellationToken)
    {
        return await ReferenceDatabase.OpenAsync(ReadOnlyConnectionString(connectionString), cancellationToken);
    }

    internal static string ReadOnlyConnectionString(string connectionString)
    {
        try
        {
            return new SqlConnectionStringBuilder(connectionString)
            {
                ApplicationIntent = ApplicationIntent.ReadOnly
            }.ConnectionString;
        }
        catch (ArgumentException exception)
        {
            throw new ConfigurationException($"Invalid connection string: {exception.Message}", exception);
        }
    }

    public GenerationResult Generate(
        ScaffoldPlan plan,
        CatalogDetails details,
        DatabaseCatalog catalog,
        Diagnostics diagnostics,
        IReadOnlyList<SeedScript> seeds)
    {
        return ScriptGenerator.Generate(plan, details, catalog, diagnostics, seeds);
    }

    public SeedScript WriteSeed(SeedTableData data, Diagnostics diagnostics)
    {
        return SeedScriptWriter.Write(data, diagnostics);
    }
}
