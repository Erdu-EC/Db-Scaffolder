namespace DbScaffolder.Planning;

internal static class DependencyRoundCalculator
{
    public static IReadOnlyDictionary<TId, int> Calculate<TItem, TId>(
        IReadOnlyList<TItem> ordered,
        Func<TItem, TId> getId,
        Func<TItem, IEnumerable<TId>> getPrerequisites)
        where TId : notnull
    {
        var rounds = new Dictionary<TId, int>(ordered.Count);

        foreach (var item in ordered)
        {
            var round = 1;

            foreach (var prerequisite in getPrerequisites(item))
            {
                if (rounds.TryGetValue(prerequisite, out var prerequisiteRound))
                {
                    round = Math.Max(round, prerequisiteRound + 1);
                }
            }

            rounds.Add(getId(item), round);
        }

        return rounds;
    }
}
