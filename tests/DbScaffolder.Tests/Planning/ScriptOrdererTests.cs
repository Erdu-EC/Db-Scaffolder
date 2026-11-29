using DbScaffolder.Common;
using DbScaffolder.Planning;
using DbScaffolder.Tests.Infrastructure;

namespace DbScaffolder.Tests.Planning;

[Category("Unit")]
public sealed class ScriptOrdererTests
{
    [Test]
    public async Task Order_CreatesDependenciesFirstEvenWhenTheirRankIsHigher_PreservesExpectedState()
    {
        var builder = new TestCatalog();
        var function = builder.ScalarFunction("App.ReadsTable");
        var table = builder.Table("App.Source");
        var view = builder.View("App.Summary");
        builder.References(view, function).References(function, table);

        var (order, warnings) = Order(builder, "App.Summary");

        await Assert.That(order).IsEqualTo("App.Source, App.ReadsTable, App.Summary");
        await Assert.That(warnings).IsEmpty();
    }

    [Test]
    public async Task Order_UsesRankThenNameForIndependentObjects_PreservesExpectedState()
    {
        var builder = new TestCatalog();
        var procedure = builder.Procedure("App.Load");
        var view = builder.View("App.A");
        builder.References(procedure, builder.Table("App.Z")).References(procedure, view);
        builder.References(procedure, builder.Table("App.B"));

        var (order, _) = Order(builder, "App.Load");

        await Assert.That(order).IsEqualTo("App.B, App.Z, App.A, App.Load");
    }

    [Test]
    public async Task Order_ForeignKeyCyclesDoNotAffectTheOrder_PreservesExpectedState()
    {
        var builder = new TestCatalog();
        var left = builder.Table("App.Left");
        var right = builder.Table("App.Right");
        builder.ForeignKey("FK_Left_Right", left, right).ForeignKey("FK_Right_Left", right, left);

        var (order, warnings) = Order(builder, "App.Right", "App.Left");

        await Assert.That(order).IsEqualTo("App.Left, App.Right");
        await Assert.That(warnings).IsEmpty();
    }

    [Test]
    public async Task Order_ProceduresCallingEachOtherAreNotACycle_PreservesExpectedState()
    {
        var builder = new TestCatalog();
        var first = builder.Procedure("App.First");
        var second = builder.Procedure("App.Second");
        builder.References(first, second).References(second, first);

        var (order, warnings) = Order(builder, "App.Second");

        await Assert.That(order).IsEqualTo("App.First, App.Second");
        await Assert.That(warnings).IsEmpty();
    }

    [Test]
    public async Task Order_BreaksRealCyclesByRankAndWarns_ThrowsOrReportsExpectedFailure()
    {
        var builder = new TestCatalog();
        var table = builder.Table("App.Account");
        var function = builder.ScalarFunction("App.NextCode");
        builder.References(builder.Constraint("DF_Account_Code", table), function);
        builder.References(function, table);

        var (order, warnings) = Order(builder, "App.Account");

        await Assert.That(order).IsEqualTo("App.NextCode, App.Account");
        await Assert.That(warnings).IsEquivalentTo(
            ["Circular dependency involving App.NextCode; it is created before some of its dependencies."]);
    }

    [Test]
    public async Task Order_TriggerGoesAfterItsTable_PreservesExpectedState()
    {
        var builder = new TestCatalog();
        var table = builder.Table("App.Zeta");
        builder.Trigger("App.AAA", table);

        var (order, _) = Order(builder, "App.AAA");

        await Assert.That(order).IsEqualTo("App.Zeta, App.AAA");
    }

    private static (string Order, IReadOnlyList<string> Warnings) Order(TestCatalog builder, params string[] roots)
    {
        var catalog = builder.Build();
        var selection = DependencyResolver.Resolve(catalog, Options.Roots(roots), new Diagnostics());
        var diagnostics = new Diagnostics();
        var ordered = ScriptOrderer.Order(selection, catalog, diagnostics);
        return (string.Join(", ", ordered.Select(obj => obj.Name.ToString())), diagnostics.DistinctMessages(DiagnosticSeverity.Warning));
    }
}
