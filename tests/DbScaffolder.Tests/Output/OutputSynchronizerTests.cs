using DbScaffolder.Output;
using DbScaffolder.Scripting;
using DbScaffolder.Tests.Infrastructure;

namespace DbScaffolder.Tests.Output;

[Category("Unit")]
public sealed class OutputSynchronizerTests
{
    private static readonly string Generated = new ScriptBuilder().Batch("SELECT 1;").Build();
    private static readonly string GeneratedV2 = new ScriptBuilder().Batch("SELECT 2;").Build();

    [Test]
    public async Task Compare_ClassifiesEveryFile_PreservesExpectedState()
    {
        using var directory = new TempDirectory();
        directory.Write("app/tables/001_A.sql", Generated);
        directory.Write("app/tables/002_B.sql", Generated);
        directory.Write("app/tables/003_Stale.sql", Generated);
        directory.Write("dependencies/tables/200_Manual.sql", "CREATE TABLE Manual (Id int);");
        directory.Write("README.md", "docs");

        var changes = OutputSynchronizer.Compare(directory.Path, [
            new GeneratedScript("app/tables/001_A.sql", Generated),
            new GeneratedScript("app/tables/002_B.sql", GeneratedV2),
            new GeneratedScript("app/views/004_C.sql", Generated)
        ]);

        await Assert.That(changes.Added).IsEquivalentTo(["app/views/004_C.sql"]);
        await Assert.That(changes.Updated).IsEquivalentTo(["app/tables/002_B.sql"]);
        await Assert.That(changes.Removed).IsEquivalentTo(["app/tables/003_Stale.sql"]);
        await Assert.That(changes.Unmanaged).IsEquivalentTo(["dependencies/tables/200_Manual.sql"]);
    }

    [Test]
    public async Task Compare_IgnoresLineEndingsConvertedByGit_PreservesExpectedState()
    {
        using var directory = new TempDirectory();
        directory.Write("app/tables/001_A.sql", Generated.Replace("\n", "\r\n"));

        var changes = OutputSynchronizer.Compare(directory.Path, [new GeneratedScript("app/tables/001_A.sql", Generated)]);

        await Assert.That(changes.HasChanges).IsFalse();
    }

    [Test]
    public async Task Apply_WritesAndDeletesOnlyGeneratedFiles_ProducesExpectedResult()
    {
        using var directory = new TempDirectory();
        directory.Write("app/tables/001_A.sql", Generated);
        directory.Write("app/procedures/009_Stale.sql", Generated);
        directory.Write("dependencies/tables/200_Manual.sql", "CREATE TABLE Manual (Id int);");
        GeneratedScript[] scripts = [new("app/tables/001_A.sql", GeneratedV2), new("app/views/002_B.sql", Generated)];

        OutputSynchronizer.Apply(directory.Path, scripts, OutputSynchronizer.Compare(directory.Path, scripts));

        await Assert.That(directory.Read("app/tables/001_A.sql")).IsEqualTo(GeneratedV2);
        await Assert.That(directory.Read("app/views/002_B.sql")).IsEqualTo(Generated);
        await Assert.That(directory.Exists("app/procedures")).IsFalse();
        await Assert.That(directory.Exists("dependencies/tables/200_Manual.sql")).IsTrue();
        await Assert.That(OutputSynchronizer.Compare(directory.Path, scripts).HasChanges).IsFalse();
    }
}
