using DbScaffolder.SqlServer;

namespace DbScaffolder.Tests.SqlServer;

[Category("Unit")]
public sealed class SqlQueriesTests
{
    [Test]
    public async Task SqlQueries_NamedQueries_AreEmbeddedAndNonEmpty()
    {
        foreach (var name in SqlQueries.Names)
        {
            var sql = SqlQueries.Get(name);

            await Assert.That(string.IsNullOrWhiteSpace(sql)).IsFalse();
            await Assert.That(sql).Contains("SELECT");
        }
    }

    [Test]
    public async Task SqlQueries_EmbeddedQueries_AreListed()
    {
        var embedded = typeof(SqlQueries).Assembly
            .GetManifestResourceNames()
            .Where(name => name.StartsWith("queries/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();
        var listed = SqlQueries.Names.Select(SqlQueries.ResourceName).Order(StringComparer.Ordinal).ToList();

        await Assert.That(embedded).IsEquivalentTo(listed);
    }

    [Test]
    public async Task SqlQueries_IdLists_UseJsonParameterNotFormattedText()
    {
        foreach (var name in SqlQueries.Names)
        {
            var sql = SqlQueries.Get(name);

            await Assert.That(sql).DoesNotContain("{0}");

            if (sql.Contains("@ids", StringComparison.Ordinal))
            {
                await Assert.That(sql).Contains("OPENJSON(@ids) WITH (value int '$')");
            }
        }
    }

    [Test]
    public async Task IdsParameter_IsSortedInvariantJson_ProducesExpectedResult()
    {
        var parameter = SqlCommandRunner.IdsParameter([30, 4, 1_000_000]);

        await Assert.That(parameter.ParameterName).IsEqualTo("@ids");
        await Assert.That(parameter.Value).IsEqualTo("[4,30,1000000]");
        await Assert.That(SqlCommandRunner.IdsParameter([]).Value).IsEqualTo("[]");
    }
}
