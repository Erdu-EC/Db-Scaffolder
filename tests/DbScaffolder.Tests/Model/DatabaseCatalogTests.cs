using DbScaffolder.Model;
using DbScaffolder.Tests.Infrastructure;

namespace DbScaffolder.Tests.Model;

[Category("Unit")]
public sealed class DatabaseCatalogTests
{
    [Test]
    public async Task UnresolvedReferenceWithoutSchema_ResolvesInOwnSchemaBeforeDbo_ThrowsOrReportsExpectedFailure()
    {
        var builder = new TestCatalog();
        var view = builder.View("GL.Summary");
        var own = builder.Table("GL.Account");
        builder.Table("dbo.Account");
        var dboOnly = builder.Table("dbo.Setting");
        builder.ReferencesByName(view, null, "Account").ReferencesByName(view, null, "Setting");

        var references = builder.Build().GetReferences(DbObjectId.Object(view));

        await Assert.That(references).IsEquivalentTo([DbObjectId.Object(own), DbObjectId.Object(dboOnly)]);
    }

    [Test]
    public async Task ReferenceToAnotherDatabase_IsExternalAndNotAnEdge_ReturnsExpectedResult()
    {
        var builder = new TestCatalog();
        var view = builder.View("GL.Summary");
        builder.ReferencesExternal(view, "ERP", "dbo", "Branch");

        var catalog = builder.Build();

        await Assert.That(catalog.GetReferences(DbObjectId.Object(view))).IsEmpty();
        await Assert.That(catalog.GetExternalReferences(DbObjectId.Object(view))).IsEquivalentTo(["ERP.dbo.Branch"]);
    }

    [Test]
    public async Task ReferenceToSameDatabaseByName_IsResolvedLocally_PreservesExpectedState()
    {
        var builder = new TestCatalog();
        var view = builder.View("GL.Summary");
        var table = builder.Table("GL.Account");
        builder.ReferencesExternal(view, TestCatalog.DatabaseName, "GL", "Account");

        var references = builder.Build().GetReferences(DbObjectId.Object(view));

        await Assert.That(references).IsEquivalentTo([DbObjectId.Object(table)]);
    }

    [Test]
    public async Task TriggerPseudoTables_AreNotReportedAsUnresolved_PreservesExpectedState()
    {
        var builder = new TestCatalog();
        var table = builder.Table("GL.Account");
        var trigger = builder.Trigger("GL.AccountAfterUpdate", table);
        builder.ReferencesByName(trigger, null, "INSERTED").ReferencesByName(trigger, null, "deleted");
        builder.ReferencesByName(trigger, null, "#Temp");

        var unresolved = builder.Build().GetUnresolvedReferences(DbObjectId.Object(trigger));

        await Assert.That(unresolved).IsEquivalentTo(["#Temp"]);
    }

    [Test]
    public async Task ConstraintDependencies_AreAttributedToTheirTable_PreservesExpectedState()
    {
        var builder = new TestCatalog();
        var table = builder.Table("GL.Account");
        var function = builder.ScalarFunction("GL.NextCode");
        var defaultConstraint = builder.Constraint("DF_Account_Code", table);
        builder.References(defaultConstraint, function);

        var references = builder.Build().GetReferences(DbObjectId.Object(table));

        await Assert.That(references).IsEquivalentTo([DbObjectId.Object(function)]);
    }

    [Test]
    public async Task TableTypeColumnsUsingAliasTypes_AreReferencesOfTheTableType_ReturnsExpectedResult()
    {
        var builder = new TestCatalog();
        var tableType = builder.TableType("GL.IdList");
        var alias = builder.AliasType("GL.Code");
        builder.UsesType(tableType + 10_000, alias);

        var references = builder.Build().GetReferences(DbObjectId.Type(tableType));

        await Assert.That(references).IsEquivalentTo([DbObjectId.Type(alias)]);
    }
}
