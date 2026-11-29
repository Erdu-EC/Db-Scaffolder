using DbScaffolder.Common;
using DbScaffolder.Model;
using DbScaffolder.Planning;
using DbScaffolder.Tests.Infrastructure;

namespace DbScaffolder.Tests.Cli.Reporting;

internal static class ReportingFixture
{
    public static (DatabaseCatalog Catalog, ScaffoldPlan Plan) Create()
    {
        var builder = new TestCatalog();
        var account = builder.Table("App.Account");
        var helper = builder.Table("dbo.Helper");
        var gone = builder.Table("Ext.Gone");
        var summary = builder.View("App.Summary");
        builder.References(summary, account).References(summary, helper).ReferencesByName(summary, null, "#temp");
        builder.ForeignKey("FK_Account_Gone", account, gone);

        var catalog = builder.Build();
        var plan = ScaffoldPlanner.Create(
            catalog,
            Options.Roots("App.Summary", "App.Account"),
            [ObjectName.Parse("App.Account")],
            new Diagnostics());
        return (catalog, plan);
    }
}
