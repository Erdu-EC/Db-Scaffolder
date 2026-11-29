using DbScaffolder.Model;

namespace DbScaffolder.Common;

internal static class SeedDataLimit
{
    public const int MaxRows = 50_000;

    public static void EnsureNotExceeded(ObjectName table, int rowCount)
    {
        if (rowCount >= MaxRows)
        {
            throw new ConfigurationException(
                $"Seed table {table} has more than {MaxRows} rows; seeds are meant for small catalog tables.");
        }
    }
}
