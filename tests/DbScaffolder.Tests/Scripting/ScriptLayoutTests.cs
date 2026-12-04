using DbScaffolder.Model;
using DbScaffolder.Scripting;

namespace DbScaffolder.Tests.Scripting;

[Category("Unit")]
public sealed class ScriptLayoutTests
{
    [Test]
    public async Task ObjectPath_UsesDependencyRoundAndKeepsRootCategories_ProducesExpectedResult()
    {
        var table = Object("App", "Account", DbObjectKind.Table);
        var view = Object("App", "Summary", DbObjectKind.View);

        await Assert.That(ScriptLayout.ObjectPath(table, 1, isRoot: true)).IsEqualTo("app/tables/001_App.Account.sql");
        await Assert.That(ScriptLayout.ObjectPath(view, 2, isRoot: false)).IsEqualTo("dependencies/views/002_App.Summary.sql");
        await Assert.That(ScriptLayout.SchemasPath()).IsEqualTo("dependencies/schemas/000_Schemas.sql");
    }

    [Test]
    public async Task SeedPath_UsesItsOwnDependencyRound_ProducesExpectedResult()
    {
        await Assert.That(ScriptLayout.SeedPath(new ObjectName("Ref", "Status"), 1)).IsEqualTo("S001_Ref.Status.sql");
        await Assert.That(ScriptLayout.SeedPath(new ObjectName("App", "Account"), 2)).IsEqualTo("S002_App.Account.sql");
    }

    [Test]
    public async Task SeedPath_SortsAfterEveryNumberedSchemaScriptWhenFlattened_ProducesExpectedResult()
    {
        var schemaPath = ScriptLayout.ObjectPath(Object("App", "Summary", DbObjectKind.View), 1000, isRoot: true);
        var seedPath = ScriptLayout.SeedPath(new ObjectName("App", "Account"), 1);
        var schemaFileName = Path.GetFileName(schemaPath);
        var seedFileName = Path.GetFileName(seedPath);

        await Assert.That(StringComparer.Ordinal.Compare(schemaFileName, seedFileName)).IsLessThan(0);
    }

    [Test]
    public async Task Number_UsesMinimumWidthAndExpandsWithoutDependingOnScriptCount_ProducesExpectedResult()
    {
        var table = Object("App", "Account", DbObjectKind.Table);

        await Assert.That(ScriptLayout.ObjectPath(table, 999, isRoot: true)).IsEqualTo("app/tables/999_App.Account.sql");
        await Assert.That(ScriptLayout.ObjectPath(table, 1000, isRoot: true)).IsEqualTo("app/tables/1000_App.Account.sql");
    }

    [Test]
    public async Task FileNames_ReplaceInvalidCharacters_ThrowsOrReportsExpectedFailure()
    {
        var odd = Object("A/B", "we:ird*na?me", DbObjectKind.Table);

        await Assert.That(ScriptLayout.ObjectPath(odd, 1, isRoot: true)).IsEqualTo("app/tables/001_A_B.we_ird_na_me.sql");
        await Assert.That(ScriptLayout.SeedPath(new ObjectName("A|B", "x<y>"), 2)).IsEqualTo("S002_A_B.x_y_.sql");
    }

    private static DbObject Object(string schema, string name, DbObjectKind kind)
    {
        return new DbObject(DbObjectId.Object(1), new ObjectName(schema, name), kind, "U");
    }
}
