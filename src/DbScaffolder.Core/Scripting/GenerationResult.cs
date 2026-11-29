using DbScaffolder.Model;

namespace DbScaffolder.Scripting;

internal sealed record GeneratedScript(string RelativePath, string Content);

internal sealed record GenerationResult(
    IReadOnlyList<GeneratedScript> SchemaScripts,
    IReadOnlyList<GeneratedScript> SeedScripts)
{
    public int Count
    {
        get
        {
            return SchemaScripts.Count + SeedScripts.Count;
        }
    }
}

internal sealed record SeedScript(ObjectName Name, int RowCount, IReadOnlyList<string> Batches);
