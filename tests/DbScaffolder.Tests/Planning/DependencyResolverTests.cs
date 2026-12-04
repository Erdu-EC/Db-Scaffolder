using DbScaffolder.Common;
using DbScaffolder.Model;
using DbScaffolder.Planning;
using DbScaffolder.Tests.Infrastructure;

namespace DbScaffolder.Tests.Planning;

[Category("Unit")]
public sealed class DependencyResolverTests
{
    [Test]
    public async Task Resolve_SelectsRootObjectsAndTheirTransitiveReferencesOnly_PreservesExpectedState()
    {
        var builder = new TestCatalog();
        var view = builder.View("GL.Summary");
        var function = builder.ScalarFunction("GL.Format");
        var table = builder.Table("GL.Account");
        builder.Table("GL.Unused");
        builder.References(view, function).References(function, table);

        var selection = DependencyResolver.Resolve(builder.Build(), Options.Roots("GL.Summary"), new Diagnostics());

        await Assert.That(Names(selection)).IsEquivalentTo(["GL.Summary", "GL.Format", "GL.Account"]);
        await Assert.That(selection.Get(DbObjectId.Object(table)).Origin!.Name.ToString()).IsEqualTo("GL.Format");
    }

    [Test]
    public async Task Resolve_SelectsTablesAndViewsFromScaffoldSchemasAsRoots()
    {
        var builder = new TestCatalog();
        builder.Table("GL.Account");
        builder.View("GL.Summary");
        builder.Procedure("GL.Refresh");
        builder.Table("Core.SystemUser");

        var selection = DependencyResolver.Resolve(
            builder.Build(),
            Options.Roots() with { RootSchemas = ["GL"] },
            new Diagnostics());

        await Assert.That(Names(selection)).IsEquivalentTo(["GL.Account", "GL.Summary"]);
        await Assert.That(selection.Objects.All(item => item.IsRoot)).IsTrue();
    }

    [Test]
    public async Task Resolve_SelectsAllTablesAndViewsWhenScaffoldHasNoFilters()
    {
        var builder = new TestCatalog();
        builder.Table("GL.Account");
        builder.View("GL.Summary");
        builder.Procedure("GL.Refresh");
        builder.Table("Core.SystemUser");

        var selection = DependencyResolver.Resolve(
            builder.Build(),
            Options.Roots() with { IncludeAllScaffoldableObjects = true },
            new Diagnostics());

        await Assert.That(Names(selection))
            .IsEquivalentTo(["GL.Account", "GL.Summary", "Core.SystemUser"]);
    }

    [Test]
    public async Task Resolve_DoesNotSelectNorTraverseExcludedObjects_ThrowsOrReportsExpectedFailure()
    {
        var builder = new TestCatalog();
        var view = builder.View("GL.Summary");
        var excluded = builder.Table("GL.Account");
        var behindExcluded = builder.ScalarFunction("GL.Format");
        builder.References(view, excluded).References(excluded, behindExcluded);

        var selection = DependencyResolver.Resolve(
            builder.Build(),
            Options.Roots("GL.Summary").WithExclude("GL.Account"), new Diagnostics());

        await Assert.That(Names(selection)).IsEquivalentTo(["GL.Summary"]);
        await Assert.That(selection.IsExcluded(DbObjectId.Object(excluded))).IsTrue();
    }

    [Test]
    public async Task Resolve_DoesNotFollowForeignKeysByDefault_ThrowsOrReportsExpectedFailure()
    {
        var builder = new TestCatalog();
        var table = builder.Table("GL.Account");
        builder.ForeignKey("FK_Account_Status", table, builder.Table("GL.AccountStatus"));

        var selection = DependencyResolver.Resolve(builder.Build(), Options.Roots("GL.Account"), new Diagnostics());

        await Assert.That(Names(selection)).IsEquivalentTo(["GL.Account"]);
    }

    [Test]
    public async Task Resolve_FollowsForeignKeysWhenRequested_PreservesExpectedState()
    {
        var builder = new TestCatalog();
        var table = builder.Table("GL.Account");
        var status = builder.Table("GL.AccountStatus");
        builder.ForeignKey("FK_Account_Status", table, status);
        builder.ForeignKey("FK_AccountStatus_Group", status, builder.Table("GL.StatusGroup"));

        var selection = DependencyResolver.Resolve(
            builder.Build(),
            Options.Roots("GL.Account") with { FollowForeignKeys = true },
            new Diagnostics());

        await Assert.That(Names(selection)).IsEquivalentTo(["GL.Account", "GL.AccountStatus", "GL.StatusGroup"]);
    }

    [Test]
    public async Task Resolve_IncludesTriggersOfSelectedTablesAndWhatTheyReference_PreservesExpectedState()
    {
        var builder = new TestCatalog();
        var table = builder.Table("GL.Account");
        var trigger = builder.Trigger("GL.AccountAfterUpdate", table);
        builder.References(trigger, builder.Table("GL.AccountLog"));

        var selection = DependencyResolver.Resolve(builder.Build(), Options.Roots("GL.Account"), new Diagnostics());

        await Assert.That(Names(selection)).IsEquivalentTo(["GL.Account", "GL.AccountAfterUpdate", "GL.AccountLog"]);
    }

    [Test]
    public async Task Resolve_SkipsTriggersWhenDisabled_ThrowsOrReportsExpectedFailure()
    {
        var builder = new TestCatalog();
        builder.Trigger("GL.AccountAfterUpdate", builder.Table("GL.Account"));

        var selection = DependencyResolver.Resolve(
            builder.Build(),
            Options.Roots("GL.Account") with { IncludeTriggers = false },
            new Diagnostics());

        await Assert.That(Names(selection)).IsEquivalentTo(["GL.Account"]);
    }

    [Test]
    public async Task Resolve_TriggerRootObjectBringsItsTable_PreservesExpectedState()
    {
        var builder = new TestCatalog();
        builder.Trigger("GL.AccountAfterUpdate", builder.Table("GL.Account"));

        var selection = DependencyResolver.Resolve(
            builder.Build(),
            Options.Roots("GL.AccountAfterUpdate") with { IncludeTriggers = false },
            new Diagnostics());

        await Assert.That(Names(selection)).IsEquivalentTo(["GL.AccountAfterUpdate", "GL.Account"]);
    }

    [Test]
    public async Task Resolve_UnsupportedReferenceIsSkippedWithWarning_ThrowsOrReportsExpectedFailure()
    {
        var builder = new TestCatalog();
        var view = builder.View("GL.Summary");
        builder.References(view, builder.Synonym("GL.RemoteAccount"));

        var diagnostics = new Diagnostics();
        var selection = DependencyResolver.Resolve(builder.Build(), Options.Roots("GL.Summary"), diagnostics);

        await Assert.That(Names(selection)).IsEquivalentTo(["GL.Summary"]);
        await Assert.That(diagnostics.DistinctMessages(DiagnosticSeverity.Warning)).Contains(
            "GL.Summary references GL.RemoteAccount (type SN), which cannot be scripted; it is skipped.");
    }

    [Test]
    public async Task Resolve_WarnsAboutReferencesToOtherDatabases_ThrowsOrReportsExpectedFailure()
    {
        var builder = new TestCatalog();
        builder.ReferencesExternal(builder.View("GL.Summary"), "ERP", "dbo", "Branch");

        var diagnostics = new Diagnostics();
        DependencyResolver.Resolve(builder.Build(), Options.Roots("GL.Summary"), diagnostics);

        await Assert.That(diagnostics.DistinctMessages(DiagnosticSeverity.Warning)).Contains(
            "GL.Summary references ERP.dbo.Branch in another database; it is not generated.");
    }

    [Test]
    public async Task Resolve_InvalidDeclaredObjectsFailListingAllOfThem_ThrowsOrReportsExpectedFailure()
    {
        var builder = new TestCatalog();
        builder.Table("GL.Account");

        var exception = Assert.Throws<ConfigurationException>(() => DependencyResolver.Resolve(
            builder.Build(),
            Options.Roots("GL.Missing", "GL.Account").WithExclude("GL.Account"),
            new Diagnostics()));

        await Assert.That(exception.Message).Contains("declared object GL.Missing does not exist");
        await Assert.That(exception.Message).Contains("declared object GL.Account is also excluded");
    }

    private static IEnumerable<string> Names(Selection selection)
    {
        return selection.Objects.Select(selected => selected.Object.Name.ToString());
    }
}
