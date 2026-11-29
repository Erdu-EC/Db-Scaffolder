using DbScaffolder.Common;
using DbScaffolder.Model;
using DbScaffolder.Planning;
using DbScaffolder.Tests.Infrastructure;

namespace DbScaffolder.Tests.Planning;

[Category("Unit")]
public sealed class SeedOrdererTests
{
    [Test]
    public async Task Order_InsertsReferencedTablesFirst_ProducesExpectedResult()
    {
        var builder = new TestCatalog();
        var child = builder.Table("App.Child");
        var parent = builder.Table("App.Parent");
        var status = builder.Table("App.Status");
        builder.ForeignKey("FK_Child_Parent", child, parent).ForeignKey("FK_Parent_Status", parent, status);

        var ordered = SeedOrderer.Order(Names("App.Child", "App.Parent", "App.Status"), builder.Build(), new Diagnostics());

        await Assert.That(string.Join(",", ordered.Select(table => table.Name.Name))).IsEqualTo("Status,Parent,Child");
    }

    [Test]
    public async Task Order_UnrelatedTablesGoByName_PreservesExpectedState()
    {
        var builder = new TestCatalog();
        builder.Table("App.Zeta");
        builder.Table("App.Alpha");

        var ordered = SeedOrderer.Order(Names("App.Zeta", "App.Alpha"), builder.Build(), new Diagnostics());

        await Assert.That(string.Join(",", ordered.Select(table => table.Name.Name))).IsEqualTo("Alpha,Zeta");
    }

    [Test]
    public async Task Order_SelfReferenceIsNotACycle_PreservesExpectedState()
    {
        var builder = new TestCatalog();
        var tree = builder.Table("App.Tree");
        builder.ForeignKey("FK_Tree_Parent", tree, tree);
        var diagnostics = new Diagnostics();

        var ordered = SeedOrderer.Order(Names("App.Tree"), builder.Build(), diagnostics);

        await Assert.That(ordered.Count).IsEqualTo(1);
        await Assert.That(diagnostics.Items).IsEmpty();
    }

    [Test]
    public async Task Order_CycleWarnsAndKeepsEveryTable_ThrowsOrReportsExpectedFailure()
    {
        var builder = new TestCatalog();
        var left = builder.Table("App.Left");
        var right = builder.Table("App.Right");
        builder.ForeignKey("FK_Left_Right", left, right).ForeignKey("FK_Right_Left", right, left);
        var diagnostics = new Diagnostics();

        var ordered = SeedOrderer.Order(Names("App.Left", "App.Right"), builder.Build(), diagnostics);

        await Assert.That(ordered.Count).IsEqualTo(2);
        await Assert.That(diagnostics.Items.Single().Message).Contains("cycle");
    }

    [Test]
    public async Task Order_RejectsViewsAndMissingObjects_ThrowsOrReportsExpectedFailure()
    {
        var builder = new TestCatalog();
        builder.View("App.Summary");
        var catalog = builder.Build();

        var view = Assert.Throws<ConfigurationException>(() => SeedOrderer.Order(Names("App.Summary"), catalog, new Diagnostics()));
        var missing = Assert.Throws<ConfigurationException>(() => SeedOrderer.Order(Names("App.Nope"), catalog, new Diagnostics()));

        await Assert.That(view.Message).Contains("can only list tables");
        await Assert.That(missing.Message).Contains("does not exist");
    }

    private static List<ObjectName> Names(params string[] names)
    {
        return names.Select(ObjectName.Parse).ToList();
    }
}
