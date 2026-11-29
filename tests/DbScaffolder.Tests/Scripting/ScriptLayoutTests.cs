using DbScaffolder.Model;
using DbScaffolder.Scripting;

namespace DbScaffolder.Tests.Scripting;

[Category("Unit")]
public sealed class ScriptLayoutTests
{
    [Test]
    public async Task ObjectPath_SplitsRootsFromDependenciesByCategoryAndNumbersFromOne_ProducesExpectedResult()
    {
        var layout = new ScriptLayout(objectCount: 3, seedScriptCount: 0);
        var table = Object("App", "Account", DbObjectKind.Table);
        var view = Object("App", "Summary", DbObjectKind.View);

        await Assert.That(layout.ObjectPath(table, 0, isRoot: true)).IsEqualTo("app/tables/001_App.Account.sql");
        await Assert.That(layout.ObjectPath(view, 1, isRoot: false)).IsEqualTo("dependencies/views/002_App.Summary.sql");
        await Assert.That(layout.SchemasPath()).IsEqualTo("dependencies/schemas/000_Schemas.sql");
    }

    [Test]
    public async Task SeedPath_ContinuesTheNumberingAfterTheLastObjectAndHasNoFolder_ProducesExpectedResult()
    {
        var layout = new ScriptLayout(objectCount: 5, seedScriptCount: 2);

        await Assert.That(layout.SeedPath(new ObjectName("Ref", "Status"), 0)).IsEqualTo("006_Ref.Status.sql");
        await Assert.That(layout.SeedPath(new ObjectName("App", "Account"), 1)).IsEqualTo("007_App.Account.sql");
    }

    [Test]
    public async Task Width_GrowsWithTheTotalOfObjectsAndSeedScripts_ProducesExpectedResult()
    {
        var narrow = new ScriptLayout(objectCount: 999, seedScriptCount: 0);
        var wide = new ScriptLayout(objectCount: 999, seedScriptCount: 1);
        var table = Object("App", "Account", DbObjectKind.Table);

        await Assert.That(narrow.ObjectPath(table, 998, isRoot: true)).IsEqualTo("app/tables/999_App.Account.sql");
        await Assert.That(wide.ObjectPath(table, 0, isRoot: true)).IsEqualTo("app/tables/0001_App.Account.sql");
        await Assert.That(wide.SchemasPath()).IsEqualTo("dependencies/schemas/0000_Schemas.sql");
        await Assert.That(wide.SeedPath(new ObjectName("Ref", "Status"), 0)).IsEqualTo("1000_Ref.Status.sql");
    }

    [Test]
    public async Task FileNames_ReplaceInvalidCharacters_ThrowsOrReportsExpectedFailure()
    {
        var layout = new ScriptLayout(objectCount: 1, seedScriptCount: 1);
        var odd = Object("A/B", "we:ird*na?me", DbObjectKind.Table);

        await Assert.That(layout.ObjectPath(odd, 0, isRoot: true)).IsEqualTo("app/tables/001_A_B.we_ird_na_me.sql");
        await Assert.That(layout.SeedPath(new ObjectName("A|B", "x<y>"), 0)).IsEqualTo("002_A_B.x_y_.sql");
    }

    private static DbObject Object(string schema, string name, DbObjectKind kind)
    {
        return new DbObject(DbObjectId.Object(1), new ObjectName(schema, name), kind, "U");
    }
}
