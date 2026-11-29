using System.Text.RegularExpressions;
using DbScaffolder.Common;
using DbScaffolder.Model;
using DbScaffolder.Planning;
using DbScaffolder.Scripting;
using DbScaffolder.SqlServer;
using DbScaffolder.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace DbScaffolder.IntegrationTests.SqlServer;

[Category("Integration")]
[ClassDataSource<SqlServerContainer>(Shared = SharedType.PerTestSession)]
public sealed partial class RoundTripTests(SqlServerContainer sqlServer)
{
    private const string SourceSchema = """
        CREATE SCHEMA App;
        GO
        CREATE SCHEMA Ref;
        GO
        CREATE TYPE App.Code FROM varchar(10) NOT NULL;
        GO
        CREATE TYPE App.IdList AS TABLE
        (
            Id int NOT NULL PRIMARY KEY,
            Weight decimal(9, 2) NULL DEFAULT ((1)),
            CHECK (Id > 0)
        );
        GO
        CREATE SEQUENCE App.DocumentNumber AS bigint START WITH 1000 INCREMENT BY 5 CACHE 20;
        GO
        CREATE TABLE Ref.Status (StatusId tinyint NOT NULL CONSTRAINT PK_Status PRIMARY KEY);
        GO
        CREATE TABLE App.Unused (Id int NOT NULL);
        GO
        CREATE FUNCTION App.Label(@code varchar(10)) RETURNS varchar(20)
        AS
        BEGIN
            RETURN 'L-' + @code;
        END;
        GO
        CREATE TABLE App.Parent
        (
            ParentId int IDENTITY(10, 2) NOT NULL,
            Code App.Code,
            Name nvarchar(100) COLLATE Latin1_General_BIN NOT NULL,
            Amount decimal(18, 4) NOT NULL CONSTRAINT DF_Parent_Amount DEFAULT ((0)),
            CreatedOn datetime2(3) NOT NULL CONSTRAINT DF_Parent_CreatedOn DEFAULT (sysutcdatetime()),
            Label AS (App.Label(Code)),
            Total AS (Amount * 2) PERSISTED NOT NULL,
            RowId uniqueidentifier ROWGUIDCOL NOT NULL CONSTRAINT DF_Parent_RowId DEFAULT (newid()),
            Notes nvarchar(max) NULL,
            CONSTRAINT PK_Parent PRIMARY KEY NONCLUSTERED (ParentId),
            CONSTRAINT UQ_Parent_Code UNIQUE CLUSTERED (Code DESC),
            CONSTRAINT CK_Parent_Amount CHECK (Amount >= 0)
        );
        GO
        ALTER TABLE App.Parent NOCHECK CONSTRAINT CK_Parent_Amount;
        GO
        CREATE INDEX IX_Parent_Name ON App.Parent (Name, CreatedOn DESC) INCLUDE (Notes) WHERE Amount > 0;
        GO
        CREATE TABLE App.Child
        (
            ChildId int NOT NULL CONSTRAINT PK_Child PRIMARY KEY,
            ParentId int NOT NULL,
            StatusId tinyint NOT NULL,
            SiblingId int NULL,
            CONSTRAINT FK_Child_Parent FOREIGN KEY (ParentId) REFERENCES App.Parent (ParentId) ON DELETE CASCADE,
            CONSTRAINT FK_Child_Status FOREIGN KEY (StatusId) REFERENCES Ref.Status (StatusId)
        );
        GO
        CREATE TABLE App.Sibling
        (
            SiblingId int NOT NULL CONSTRAINT PK_Sibling PRIMARY KEY,
            ChildId int NULL CONSTRAINT FK_Sibling_Child REFERENCES App.Child (ChildId)
        );
        GO
        ALTER TABLE App.Child WITH NOCHECK ADD CONSTRAINT FK_Child_Sibling FOREIGN KEY (SiblingId) REFERENCES App.Sibling (SiblingId);
        GO
        ALTER TABLE App.Child NOCHECK CONSTRAINT FK_Child_Sibling;
        GO
        CREATE VIEW App.Summary
        AS
        SELECT p.ParentId, p.Label, COUNT(c.ChildId) AS Children, MAX(s.SiblingId) AS LastSibling
        FROM App.Parent p
        LEFT JOIN App.Child c ON c.ParentId = p.ParentId
        LEFT JOIN App.Sibling s ON s.ChildId = c.ChildId
        GROUP BY p.ParentId, p.Label;
        GO
        SET ANSI_NULLS OFF;
        GO
        CREATE PROCEDURE App.LoadChildren @ids App.IdList READONLY
        AS
        BEGIN
            INSERT INTO App.Child (ChildId, ParentId, StatusId)
            SELECT NEXT VALUE FOR App.DocumentNumber, Id, 1 FROM @ids;
        END;
        GO
        SET ANSI_NULLS ON;
        GO
        CREATE TRIGGER App.ParentAudit ON App.Parent AFTER UPDATE
        AS
        SET NOCOUNT ON;
        GO
        DISABLE TRIGGER App.ParentAudit ON App.Parent;
        GO
        """;

    private static readonly ResolutionOptions Roots = Options.Roots("App.Summary", "App.LoadChildren");

    [Test]
    public async Task GeneratedScripts_RecreateTheSelectionFaithfully_ProducesExpectedResult()
    {
        var source = await sqlServer.CreateDatabaseAsync("Source");
        await ExecuteBatchesAsync(source, SourceSchema);

        var fromSource = await GenerateAsync(source);
        var target = await sqlServer.CreateDatabaseAsync("Target");

        foreach (var script in fromSource.Scripts.OrderBy(script => Path.GetFileName(script.RelativePath), StringComparer.Ordinal))
        {
            await ExecuteBatchesAsync(target, script.Content);
        }

        var fromTarget = await GenerateAsync(target);

        await Assert.That(fromSource.Warnings).IsEmpty();
        await Assert.That(Describe(fromTarget.Scripts)).IsEqualTo(Describe(fromSource.Scripts));

        var objects = await QueryAsync(target, """
            SELECT SCHEMA_NAME(schema_id) + '.' + name FROM sys.objects WHERE type IN ('U', 'V', 'P', 'FN', 'TR', 'SO')
            UNION ALL SELECT SCHEMA_NAME(schema_id) + '.' + name FROM sys.types WHERE is_user_defined = 1
            """);
        await Assert.That(objects).IsEquivalentTo([
            "App.Code", "App.IdList", "App.DocumentNumber", "App.Label", "App.Parent", "App.Child", "App.Sibling",
            "App.Summary", "App.LoadChildren", "App.ParentAudit"
        ]);

        var foreignKeys = await QueryAsync(target, "SELECT name FROM sys.foreign_keys");
        await Assert.That(foreignKeys).IsEquivalentTo(["FK_Child_Parent", "FK_Child_Sibling", "FK_Sibling_Child"]);

        var disabled = await QueryAsync(target, """
            SELECT name FROM sys.triggers WHERE is_disabled = 1
            UNION ALL SELECT name FROM sys.foreign_keys WHERE is_disabled = 1
            UNION ALL SELECT name FROM sys.check_constraints WHERE is_disabled = 1
            """);
        await Assert.That(disabled).IsEquivalentTo(["ParentAudit", "FK_Child_Sibling", "CK_Parent_Amount"]);
    }

    [Test]
    public async Task SeedData_IsCopiedFaithfullyAndInsertsParentsFirst_ProducesExpectedResult()
    {
        var source = await sqlServer.CreateDatabaseAsync("SeedSource");
        await ExecuteBatchesAsync(source, SourceSchema);
        await ExecuteBatchesAsync(source, """
            INSERT INTO Ref.Status (StatusId) VALUES (1), (2), (200);
            GO
            SET IDENTITY_INSERT App.Parent ON;
            INSERT INTO App.Parent (ParentId, Code, Name, Amount, CreatedOn, RowId, Notes) VALUES
                (10, 'A-1', N'O''Brien', 12.5000, '2024-03-09T14:05:07.123', '6F9619FF-8B86-D011-B42D-00C04FC964FF', N'line1' + NCHAR(13) + NCHAR(10) + N'line2'),
                (12, 'B-2', N'Ã‘andÃº âœ“', 0, '2020-01-01T00:00:00', 'A0EEBC99-9C0B-4EF8-BB6D-6BB9BD380A11', NULL);
            SET IDENTITY_INSERT App.Parent OFF;
            INSERT INTO App.Child (ChildId, ParentId, StatusId) VALUES (1, 10, 1), (2, 12, 200);
            """);

        var seedTables = new[] { "App.Child", "App.Parent", "Ref.Status" };
        var fromSource = await GenerateWithSeedsAsync(source, seedTables);
        var target = await sqlServer.CreateDatabaseAsync("SeedTarget");

        foreach (var script in fromSource.Scripts.OrderBy(script => Path.GetFileName(script.RelativePath), StringComparer.Ordinal))
        {
            await ExecuteBatchesAsync(target, script.Content);
        }

        const string Rows = """
            SELECT CONCAT(ParentId, '|', Code, '|', Name COLLATE DATABASE_DEFAULT, '|', Amount, '|', CONVERT(varchar(30), CreatedOn, 126), '|', RowId, '|',
                   REPLACE(REPLACE(Notes, CHAR(13), '<CR>'), CHAR(10), '<LF>'))
            FROM App.Parent
            UNION ALL SELECT CONCAT(ChildId, '|', ParentId, '|', StatusId) FROM App.Child
            UNION ALL SELECT CONCAT('status ', StatusId) FROM Ref.Status
            """;
        var copied = await QueryAsync(target, Rows);

        await Assert.That(copied.Count).IsEqualTo(7);
        await Assert.That(copied).IsEquivalentTo(await QueryAsync(source, Rows));
        // Las semillas van despues de los objetos y respetan el orden de insercion por FK.
        var paths = fromSource.Scripts.Select(script => script.RelativePath).ToList();
        var objectCount = paths.Count(path => !path.StartsWith("seeds/", StringComparison.Ordinal) && !path.Contains("/schemas/", StringComparison.Ordinal));
        var first = objectCount + 1;
        await Assert.That(string.Join(",", paths.Where(path => path.StartsWith("seeds/", StringComparison.Ordinal)).Order(StringComparer.Ordinal)))
            .IsEqualTo($"seeds/{first:000}_App.Parent.sql,seeds/{first + 1:000}_Ref.Status.sql,seeds/{first + 2:000}_App.Child.sql");
    }

    [Test]
    public async Task IndexedView_KeepsItsIndexes_PreservesExpectedState()
    {
        const string Schema = """
            CREATE SCHEMA Ix;
            GO
            CREATE TABLE Ix.Item (ItemId int NOT NULL CONSTRAINT PK_Item PRIMARY KEY, GroupId int NOT NULL, Amount int NOT NULL);
            GO
            CREATE VIEW Ix.GroupTotal WITH SCHEMABINDING AS
            SELECT GroupId, COUNT_BIG(*) AS Total, SUM(Amount) AS Amount FROM Ix.Item GROUP BY GroupId;
            GO
            CREATE UNIQUE CLUSTERED INDEX UX_GroupTotal ON Ix.GroupTotal (GroupId);
            GO
            CREATE NONCLUSTERED INDEX IX_GroupTotal_Amount ON Ix.GroupTotal (Amount DESC);
            GO
            CREATE VIEW Ix.Reader AS SELECT GroupId, Total FROM Ix.GroupTotal WITH (NOEXPAND);
            """;

        var source = await sqlServer.CreateDatabaseAsync("IndexedViewSource");
        await ExecuteBatchesAsync(source, Schema);
        var fromSource = await GenerateRootsAsync(source, "Ix.Reader");
        var target = await sqlServer.CreateDatabaseAsync("IndexedViewTarget");

        // El indice clustered permite crear Ix.Reader con NOEXPAND.
        foreach (var script in fromSource.Scripts.OrderBy(script => Path.GetFileName(script.RelativePath), StringComparer.Ordinal))
        {
            await ExecuteBatchesAsync(target, script.Content);
        }

        var indexes = await QueryAsync(target, """
            SELECT i.name + ':' + i.type_desc COLLATE DATABASE_DEFAULT FROM sys.indexes i WHERE i.object_id = OBJECT_ID('Ix.GroupTotal') ORDER BY i.index_id
            """);
        await Assert.That(indexes).IsEquivalentTo(["UX_GroupTotal:CLUSTERED", "IX_GroupTotal_Amount:NONCLUSTERED"]);
        await Assert.That(Describe((await GenerateRootsAsync(target, "Ix.Reader")).Scripts)).IsEqualTo(Describe(fromSource.Scripts));
    }

    private sealed record Generated(IReadOnlyList<GeneratedScript> Scripts, IReadOnlyList<string> Warnings);

    private static Generated Flatten(GenerationResult result, Diagnostics diagnostics)
    {
        var seeds = result.SeedScripts.Select(script => script with { RelativePath = "seeds/" + script.RelativePath });
        return new Generated([.. result.SchemaScripts, .. seeds], diagnostics.DistinctMessages(DiagnosticSeverity.Warning));
    }

    private static async Task<Generated> GenerateRootsAsync(string connectionString, params string[] roots)
    {
        return await GenerateAsync(connectionString, Options.Roots(roots), []);
    }

    private static async Task<Generated> GenerateWithSeedsAsync(string connectionString, string[] seedTables)
    {
        var roots = Options.Roots(["App.Summary", "App.LoadChildren", .. seedTables]);
        return await GenerateAsync(connectionString, roots, seedTables);
    }

    private static async Task<Generated> GenerateAsync(string connectionString)
    {
        return await GenerateAsync(connectionString, Roots, []);
    }

    private static async Task<Generated> GenerateAsync(
        string connectionString,
        ResolutionOptions options,
        string[] seedTables)
    {
        await using var database = await ReferenceDatabase.OpenAsync(connectionString, CancellationToken.None);

        var catalog = await database.ReadCatalogAsync(CancellationToken.None);
        var diagnostics = new Diagnostics();
        var plan = ScaffoldPlanner.Create(catalog, options, seedTables.Select(ObjectName.Parse).ToList(), diagnostics);
        var details = await database.ReadDefinitionsAsync(catalog, plan.Ordered, diagnostics, CancellationToken.None);
        var seeds = new List<SeedScript>();

        foreach (var table in plan.SeedTables)
        {
            var data = await database.ReadSeedRowsAsync(table, details.Tables[table.Id], diagnostics, CancellationToken.None);
            seeds.Add(SeedScriptWriter.Write(data, diagnostics));
        }

        return Flatten(ScriptGenerator.Generate(plan, details, catalog, diagnostics, seeds), diagnostics);
    }

    private static string Describe(IReadOnlyList<GeneratedScript> scripts)
    {
        return string.Join("\n\n", scripts.Select(script => $"### {script.RelativePath}\n{script.Content}"));
    }

    private static async Task ExecuteBatchesAsync(string connectionString, string script)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        foreach (var batch in GoSeparator().Split(script).Where(batch => !string.IsNullOrWhiteSpace(batch)))
        {
            await using var command = new SqlCommand(batch, connection);
            await command.ExecuteNonQueryAsync();
        }
    }

    private static async Task<List<string>> QueryAsync(string connectionString, string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();

        while (await reader.ReadAsync())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex GoSeparator();
}
