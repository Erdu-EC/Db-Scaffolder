using DbScaffolder.Common;
using DbScaffolder.Model;

namespace DbScaffolder.Tests.Common;

[Category("Unit")]
public sealed class SeedDataLimitTests
{
    [Test]
    public void EnsureNotExceeded_BelowLimit_AllowsAnotherRow()
    {
        SeedDataLimit.EnsureNotExceeded(new ObjectName("Core", "Currency"), SeedDataLimit.MaxRows - 1);
    }

    [Test]
    public async Task EnsureNotExceeded_AtLimit_ThrowsConfigurationException()
    {
        var exception = Assert.Throws<ConfigurationException>(() =>
            SeedDataLimit.EnsureNotExceeded(new ObjectName("Core", "Currency"), SeedDataLimit.MaxRows));

        await Assert.That(exception.Message).Contains($"more than {SeedDataLimit.MaxRows} rows");
    }
}
