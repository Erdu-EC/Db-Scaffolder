using DbScaffolder.Model;
using DbScaffolder.Planning;

namespace DbScaffolder.IntegrationTests.Infrastructure;

internal static class Options
{
    public static ResolutionOptions Roots(params string[] roots)
    {
        return new ResolutionOptions(
            roots.Select(ObjectName.Parse).ToList(),
            [],
            FollowForeignKeys: false,
            IncludeTriggers: true,
            [],
            IncludeAllScaffoldableObjects: false);
    }
}
