using DbScaffolder.Common;
using DbScaffolder.Model;
using DbScaffolder.Planning;
using DbScaffolder.Tests.Infrastructure;

namespace DbScaffolder.Tests.Planning;

[Category("Unit")]
public sealed class ScaffoldPlannerTests
{
    private static readonly string[] ChildAndParent = ["App.Child", "App.Parent"];

    private static List<ObjectName> SeedNames
    {
        get
        {
            return ChildAndParent.Select(ObjectName.Parse).ToList();
        }
    }

    [Test]
    public async Task Create_CreationIndexMatchesTheOrderedList_ProducesExpectedResult()
    {
        var builder = new TestCatalog();
        var view = builder.View("App.Summary");
        var table = builder.Table("App.Account");
        var helper = builder.Table("dbo.Helper");
        builder.References(view, table).References(view, helper);

        var plan = Plan(builder, ["App.Summary"], []);
        var creationIndexes = plan.Ordered.Select(obj => plan.CreationIndex[obj.Id]).ToArray();

        await Assert.That(creationIndexes).IsEquivalentTo([0, 1, 2]);
        await Assert.That(plan.CreationIndex.Count).IsEqualTo(3);
    }

    [Test]
    public async Task Create_CalculatesRoundsFromDependencyDepth_ProducesExpectedResult()
    {
        var builder = new TestCatalog();
        var view = builder.View("App.Summary");
        var table = builder.Table("App.Account");
        var helper = builder.Table("dbo.Helper");
        builder.References(view, table).References(view, helper);

        var plan = Plan(builder, ["App.Summary"], []);

        await Assert.That(plan.CreationRounds[DbObjectId.Object(table)]).IsEqualTo(1);
        await Assert.That(plan.CreationRounds[DbObjectId.Object(helper)]).IsEqualTo(1);
        await Assert.That(plan.CreationRounds[DbObjectId.Object(view)]).IsEqualTo(2);
    }

    [Test]
    public async Task Create_PlacesEachForeignKeyInTheLaterTableAndOmitsTheOnesWithoutTarget_ThrowsOrReportsExpectedFailure()
    {
        var builder = new TestCatalog();
        var account = builder.Table("App.Account");
        var group = builder.Table("App.Group");
        var owner = builder.Table("App.Owner");
        var gone = builder.Table("App.Gone");
        var tree = builder.Table("App.Tree");
        builder.ForeignKey("FK_Account_Group", account, group)
            .ForeignKey("FK_Account_Owner", account, owner)
            .ForeignKey("FK_Account_Gone", account, gone)
            .ForeignKey("FK_Tree_Parent", tree, tree);
        var view = builder.View("App.Summary");
        builder.References(view, account).References(view, group).References(view, tree);

        var catalog = builder.Build();
        var options = Options.Roots("App.Summary").WithExclude("App.Owner");
        var plan = ScaffoldPlanner.Create(catalog, options, [], new Diagnostics());

        var group2 = DbObjectId.Object(group);
        var account2 = DbObjectId.Object(account);
        var tree2 = DbObjectId.Object(tree);
        var accountEdges = catalog.GetForeignKeys(account2).ToDictionary(edge => edge.Name);
        var firstIsAccount = plan.CreationIndex[account2] > plan.CreationIndex[group2];
        var laterTable = firstIsAccount ? account2 : group2;
        var earlierTable = firstIsAccount ? group2 : account2;

        await Assert.That(plan.HostOf(accountEdges["FK_Account_Group"])).IsEqualTo(firstIsAccount ? account2 : group2);
        await Assert.That(plan.CreationRounds[laterTable]).IsGreaterThan(plan.CreationRounds[earlierTable]);
        await Assert.That(plan.HostOf(accountEdges["FK_Account_Owner"])).IsEqualTo(account2);
        await Assert.That(plan.HostOf(accountEdges["FK_Account_Gone"])).IsNull();
        await Assert.That(plan.HostOf(catalog.GetForeignKeys(tree2).Single())).IsEqualTo(tree2);
        await Assert.That(plan.OmittedForeignKeys.Select(edge => edge.Name)).IsEquivalentTo(["FK_Account_Gone"]);
    }

    [Test]
    public async Task HostOf_ComputesAnEdgeTheCatalogDoesNotKnow_ThrowsOrReportsExpectedFailure()
    {
        var builder = new TestCatalog();
        var first = builder.Table("App.First");
        var second = builder.Table("App.Second");
        builder.References(builder.View("App.Summary"), first);
        var catalog = builder.Build();
        var plan = ScaffoldPlanner.Create(catalog, Options.Roots("App.Summary", "App.First", "App.Second"), [], new Diagnostics());
        var unknown = new ForeignKeyEdge("FK_Unknown", DbObjectId.Object(first), DbObjectId.Object(second));

        var host = plan.HostOf(unknown);

        var later = plan.CreationIndex[DbObjectId.Object(first)] > plan.CreationIndex[DbObjectId.Object(second)] ? first : second;
        await Assert.That(host).IsEqualTo(DbObjectId.Object(later));
    }

    [Test]
    public async Task Create_OrdersSeedsByForeignKeysAndWarnsAboutReferencesWithoutDataAfterTheOrderingWarnings_ThrowsOrReportsExpectedFailure()
    {
        var builder = new TestCatalog();
        var child = builder.Table("App.Child");
        var parent = builder.Table("App.Parent");
        var kind = builder.Table("App.Kind");
        builder.ForeignKey("FK_Child_Parent", child, parent).ForeignKey("FK_Child_Kind", child, kind);
        var diagnostics = new Diagnostics();

        var plan = ScaffoldPlanner.Create(
            builder.Build(),
            Options.Roots("App.Child", "App.Parent", "App.Kind"),
            SeedNames,
            diagnostics);

        await Assert.That(string.Join(",", plan.SeedTables.Select(table => table.Name.Name))).IsEqualTo("Parent,Child");
        await Assert.That(plan.SeedRounds[DbObjectId.Object(parent)]).IsEqualTo(1);
        await Assert.That(plan.SeedRounds[DbObjectId.Object(child)]).IsEqualTo(2);
        await Assert.That(diagnostics.Items.Select(item => item.Message)).IsEquivalentTo([
            "Seed table App.Child has foreign key FK_Child_Kind to App.Kind, which has no seed data: "
            + "the INSERT fails if the rows reference it. Add it to 'seedData'."
        ]);
    }

    [Test]
    public async Task Create_DoesNotWarnWhenTheForeignKeyIsOmittedOrTheTargetIsSeeded_ThrowsOrReportsExpectedFailure()
    {
        var builder = new TestCatalog();
        var child = builder.Table("App.Child");
        var parent = builder.Table("App.Parent");
        var gone = builder.Table("App.Gone");
        builder.ForeignKey("FK_Child_Parent", child, parent).ForeignKey("FK_Child_Gone", child, gone);
        var diagnostics = new Diagnostics();

        ScaffoldPlanner.Create(
            builder.Build(),
            Options.Roots("App.Child", "App.Parent"),
            SeedNames,
            diagnostics);

        await Assert.That(diagnostics.Items).IsEmpty();
    }

    [Test]
    public async Task Create_RejectsSeedTablesThatAreNotTables_ThrowsOrReportsExpectedFailure()
    {
        var builder = new TestCatalog();
        builder.View("App.Summary");

        var exception = Assert.Throws<ConfigurationException>(
            () => ScaffoldPlanner.Create(
                builder.Build(),
                Options.Roots("App.Summary"),
                [ObjectName.Parse("App.Summary")],
                new Diagnostics()));

        await Assert.That(exception.Message).Contains("can only list tables");
    }

    private static ScaffoldPlan Plan(TestCatalog builder, string[] roots, string[] seeds)
    {
        return ScaffoldPlanner.Create(
            builder.Build(),
            Options.Roots(roots),
            seeds.Select(ObjectName.Parse).ToList(),
            new Diagnostics());
    }
}
