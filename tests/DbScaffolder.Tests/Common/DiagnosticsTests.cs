using DbScaffolder.Common;

namespace DbScaffolder.Tests.Common;

[Category("Unit")]
public sealed class DiagnosticsTests
{
    [Test]
    public async Task Warning_KeepsTheOrderInWhichItWasReported_ThrowsOrReportsExpectedFailure()
    {
        var diagnostics = new Diagnostics();

        diagnostics.Warning("b");
        diagnostics.Warning("a");

        await Assert.That(diagnostics.Items.Select(item => item.Message)).IsEquivalentTo(["b", "a"]);
        await Assert.That(diagnostics.Items.All(item => item.Severity == DiagnosticSeverity.Warning)).IsTrue();
        await Assert.That(string.Join(",", diagnostics.DistinctMessages(DiagnosticSeverity.Warning))).IsEqualTo("b,a");
    }

    [Test]
    public async Task DistinctMessages_DropsRepeatsKeepingTheFirstOccurrenceAndComparesOrdinally_PreservesExpectedState()
    {
        var diagnostics = new Diagnostics();

        diagnostics.Warning("x");
        diagnostics.Warning("y");
        diagnostics.Warning("x");
        diagnostics.Warning("X");

        await Assert.That(string.Join(",", diagnostics.DistinctMessages(DiagnosticSeverity.Warning))).IsEqualTo("x,y,X");
        await Assert.That(diagnostics.Items.Count).IsEqualTo(4);
    }

    [Test]
    public async Task AddRange_AppendsAfterTheExistingOnes_ReturnsExpectedResult()
    {
        var first = new Diagnostics();
        var second = new Diagnostics();
        first.Warning("1");
        second.Warning("2");
        second.Warning("1");

        first.AddRange(second);

        await Assert.That(string.Join(",", first.DistinctMessages(DiagnosticSeverity.Warning))).IsEqualTo("1,2");
        await Assert.That(first.Items.Count).IsEqualTo(3);
    }
}
