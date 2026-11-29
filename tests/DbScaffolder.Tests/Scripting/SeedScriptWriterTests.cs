using DbScaffolder.Common;
using DbScaffolder.Model;
using DbScaffolder.Scripting;

namespace DbScaffolder.Tests.Scripting;

[Category("Unit")]
public sealed class SeedScriptWriterTests
{
    private static readonly ObjectName Table = new("Ref", "Status");

    [Test]
    public async Task Write_BuildsOneInsertWithLiteralsAndNulls_ProducesExpectedResult()
    {
        var data = new SeedTableData(
            Table,
            [new SeedColumn("Id", "int", false), new SeedColumn("Name", "nvarchar", false)],
            [[1, "O'Brien"], [2, null]]);

        var script = SeedScriptWriter.Write(data, new Diagnostics());

        await Assert.That(script.RowCount).IsEqualTo(2);
        await Assert.That(script.Batches.Single()).IsEqualTo(
            "INSERT INTO [Ref].[Status] ([Id], [Name]) VALUES\n    (1, N'O''Brien'),\n    (2, NULL);\n\n");
    }

    [Test]
    public async Task Write_WrapsIdentityColumnsInIdentityInsert_ProducesExpectedResult()
    {
        var data = new SeedTableData(Table, [new SeedColumn("Id", "int", true)], [[7]]);

        var batch = SeedScriptWriter.Write(data, new Diagnostics()).Batches.Single();

        await Assert.That(batch).IsEqualTo(
            "SET IDENTITY_INSERT [Ref].[Status] ON;\n\n"
            + "INSERT INTO [Ref].[Status] ([Id]) VALUES\n    (7);\n\n"
            + "SET IDENTITY_INSERT [Ref].[Status] OFF;");
    }

    [Test]
    public async Task Write_SplitsEveryFiveHundredRows_ProducesExpectedResult()
    {
        var rows = Enumerable.Range(1, 501).Select(number => (IReadOnlyList<object?>)[number]).ToList();
        var data = new SeedTableData(Table, [new SeedColumn("Id", "int", false)], rows);

        var batch = SeedScriptWriter.Write(data, new Diagnostics()).Batches.Single();

        await Assert.That(batch.Split("INSERT INTO", StringSplitOptions.None).Length - 1).IsEqualTo(2);
        await Assert.That(batch).EndsWith("    (501);\n\n");
    }

    [Test]
    public async Task Write_WarnsAndProducesNoBatchesWhenThereAreNoRows_ThrowsOrReportsExpectedFailure()
    {
        var diagnostics = new Diagnostics();

        var script = SeedScriptWriter.Write(new SeedTableData(Table, [new SeedColumn("Id", "int", false)], []), diagnostics);

        await Assert.That(script.RowCount).IsEqualTo(0);
        await Assert.That(script.Batches).IsEmpty();
        await Assert.That(diagnostics.DistinctMessages(DiagnosticSeverity.Warning)).IsEquivalentTo(
            ["Seed table Ref.Status has no rows; no seed script is generated for it."]);
    }
}
