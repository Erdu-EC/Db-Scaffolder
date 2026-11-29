using DbScaffolder.Cli.Reporting;
using DbScaffolder.Cli;
using DbScaffolder.Output;
using DbScaffolder.Scripting;

namespace DbScaffolder.Tests.Cli.Reporting;

[Category("Unit")]
public sealed class SyncReportTests
{
    private static readonly ConsoleStyle Colored =
        ConsoleStyle.Create(ColorMode.Always, isRedirected: true, _ => null, isWindows: false);

    [Test]
    public async Task UpToDate_PrintsTheCount_ProducesExpectedResult()
    {
        var output = new StringWriter();

        new SyncReport(output, ConsoleStyle.None).WriteUpToDate(8, "/repo/generated");

        await Assert.That(TestText.NormalizeLineEndings(output.ToString()))
            .IsEqualTo(TestText.NormalizeLineEndings("Up to date: 8 scripts in /repo/generated.\n"));
    }

    [Test]
    public async Task UpToDate_IsGreenWithColor_ProducesExpectedResult()
    {
        var output = new StringWriter();

        new SyncReport(output, Colored).WriteUpToDate(8, "/repo/generated");

        await Assert.That(TestText.NormalizeLineEndings(output.ToString()))
            .IsEqualTo(TestText.NormalizeLineEndings("\e[32mUp to date: 8 scripts in /repo/generated.\e[0m\n"));
    }

    [Test]
    public async Task Differences_ListAddedUpdatedAndRemoved_ProducesExpectedResult()
    {
        var output = new StringWriter();

        new SyncReport(output, ConsoleStyle.None).WriteDifferences(Compared(["a.sql"], ["b.sql"], ["c.sql"]));

        await Assert.That(TestText.NormalizeLineEndings(output.ToString())).IsEqualTo(TestText.NormalizeLineEndings(
            "/out/schema differs from the reference database:\n  + a.sql\n  ~ b.sql\n  - c.sql\n"));
    }

    [Test]
    public async Task Differences_UseRedHeaderAndTheChangeColors_ProducesExpectedResult()
    {
        var output = new StringWriter();

        new SyncReport(output, Colored).WriteDifferences(Compared(["a.sql"], ["b.sql"], ["c.sql"]));

        await Assert.That(TestText.NormalizeLineEndings(output.ToString())).IsEqualTo(TestText.NormalizeLineEndings(
            "\e[31m/out/schema differs from the reference database:\e[0m\n"
            + "\e[32m  + a.sql\e[0m\n\e[33m  ~ b.sql\e[0m\n\e[31m  - c.sql\e[0m\n"));
    }

    [Test]
    public async Task Written_SummarizesTheCountsAndListsTheChanges_ProducesExpectedResult()
    {
        var output = new StringWriter();

        new SyncReport(output, ConsoleStyle.None).WriteWritten(Compared(["a.sql", "d.sql"], [], ["c.sql"], scripts: 5));

        await Assert.That(TestText.NormalizeLineEndings(output.ToString())).IsEqualTo(TestText.NormalizeLineEndings(
            "Wrote /out/schema: 2 added, 0 updated, 1 removed, 5 scripts in total.\n  + a.sql\n  + d.sql\n  - c.sql\n"));
    }

    [Test]
    public async Task Written_ColorsOnlyTheCountsThatAreNotZero_ProducesExpectedResult()
    {
        var output = new StringWriter();

        new SyncReport(output, Colored).WriteWritten(Compared(["a.sql"], [], [], scripts: 1));

        await Assert.That(TestText.NormalizeLineEndings(output.ToString())).IsEqualTo(TestText.NormalizeLineEndings(
            "Wrote /out/schema: \e[32m1 added\e[0m, 0 updated, 0 removed, 1 scripts in total.\n\e[32m  + a.sql\e[0m\n"));
    }

    [Test]
    public async Task Written_PrintsNothingForAnEmptyFolderWithoutChanges_ThrowsOrReportsExpectedFailure()
    {
        var output = new StringWriter();

        new SyncReport(output, ConsoleStyle.None).WriteWritten(Compared([], [], [], scripts: 0));

        await Assert.That(output.ToString()).IsEqualTo("");
    }

    private static ComparedTarget Compared(string[] added, string[] updated, string[] removed, int scripts = 3)
    {
        var generated = Enumerable.Range(1, scripts).Select(number => new GeneratedScript($"{number}.sql", "x")).ToList();
        return new ComparedTarget(
            new OutputTarget("/out/schema", generated),
            new OutputChanges(added, updated, removed, []));
    }
}
