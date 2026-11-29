using DbScaffolder.Application;
using DbScaffolder.Cli.Reporting;
using DbScaffolder.Common;

namespace DbScaffolder.Tests.Cli.Reporting;

[Category("Unit")]
public sealed class PlanReportTests
{
    [Test]
    public async Task HeaderSummaryAndPlan_PrintTheCurrentText_ProducesExpectedResult()
    {
        var (catalog, plan) = ReportingFixture.Create();
        var output = new StringWriter();
        var report = new PlanReport(output);

        report.WriteHeader(new PlanOutcome("TestDb", "server01", catalog, plan, [], new Diagnostics()));
        report.WriteSummary(plan);
        report.WritePlan(plan, catalog);

        await Assert.That(TestText.NormalizeLineEndings(output.ToString())).IsEqualTo(TestText.NormalizeLineEndings(
            "Reference database: TestDb (server01)\n"
            + "Selected 3 objects (2 declared objects, 1 dependencies): 2 tables, 1 views\n"
            + "\n"
            + "Creation order:\n"
            + $"  {"App.Account",-60} {"table",-22} declared\n"
            + $"  {"dbo.Helper",-60} {"table",-22} referenced by App.Summary\n"
            + $"  {"App.Summary",-60} {"view",-22} declared\n"
            + "\n"
            + "Omitted foreign keys (1), the referenced table is not generated:\n"
            + "  App.Account.FK_Account_Gone -> Ext.Gone\n"
            + "\n"
            + "Unresolved references (1): names the code uses that are not database objects "
            + "(temp tables, CTEs, aliases) or that no longer exist:\n"
            + "  App.Summary -> #temp\n"));
    }

    [Test]
    public async Task SeedPlan_ListsRowCountsInInsertionOrderAndIsSilentWithoutSeeds_ThrowsOrReportsExpectedFailure()
    {
        var (_, plan) = ReportingFixture.Create();
        var output = new StringWriter();
        var report = new PlanReport(output);

        report.WriteSeedPlan([]);
        await Assert.That(output.ToString()).IsEqualTo("");

        report.WriteSeedPlan([new SeedTableCount(plan.Ordered[0], 12)]);
        await Assert.That(TestText.NormalizeLineEndings(output.ToString())).IsEqualTo(TestText.NormalizeLineEndings(
            "\nSeed data (insertion order):\n" + $"  {"App.Account",-60} 12 rows\n"));
    }

    [Test]
    public async Task SeedSummaryAndOmittedNotice_PrintOnlyWhenThereIsSomethingToSay_ThrowsOrReportsExpectedFailure()
    {
        var (_, plan) = ReportingFixture.Create();
        var output = new StringWriter();
        var report = new PlanReport(output);

        report.WriteSeedSummary(new SeedSummary(0, 0, 0));
        await Assert.That(output.ToString()).IsEqualTo("");

        report.WriteSeedSummary(new SeedSummary(3, 42, 2));
        report.WriteOmittedForeignKeysNotice(plan);

        await Assert.That(TestText.NormalizeLineEndings(output.ToString())).IsEqualTo(TestText.NormalizeLineEndings(
            "Seed data: 42 rows from 2 tables.\n"
            + "Omitted 1 foreign keys to tables outside the selection (see 'plan').\n"));
    }
}
