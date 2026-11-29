using DbScaffolder.Scripting;

namespace DbScaffolder.Output;

internal sealed record OutputTarget(string Directory, IReadOnlyList<GeneratedScript> Scripts);

internal sealed record ComparedTarget(OutputTarget Target, OutputChanges Changes);
