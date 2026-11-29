using DbScaffolder.Model;
using DbScaffolder.Planning;

namespace DbScaffolder.Configuration;

internal sealed record ScaffoldSettings(
    string ManifestPath,
    string DatabaseEngine,
    string ConnectionString,
    string OutputDirectory,
    ResolutionOptions Resolution,
    IReadOnlyList<ObjectName>? SeedTables = null
)
{
    public string SchemaOutputDirectory => Path.Combine(OutputDirectory, "schema");

    public string SeedOutputDirectory => Path.Combine(OutputDirectory, "seeds");
}
