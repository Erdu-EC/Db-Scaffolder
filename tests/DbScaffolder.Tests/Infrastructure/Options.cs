using DbScaffolder.Model;
using DbScaffolder.Planning;

namespace DbScaffolder.Tests.Infrastructure;

internal static class Options
{
    public static ResolutionOptions Roots(params string[] roots)
    {
        return new ResolutionOptions(
            Names(roots),
            [],
            FollowForeignKeys: false,
            IncludeTriggers: true,
            [],
            IncludeAllScaffoldableObjects: false);
    }

    public static ResolutionOptions WithExclude(this ResolutionOptions options, params string[] names)
    {
        return options with { Exclude = Names(names) };
    }

    private static List<ObjectName> Names(IEnumerable<string> names)
    {
        return names.Select(ObjectName.Parse).ToList();
    }
}
