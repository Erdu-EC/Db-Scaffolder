using DbScaffolder.Model;
using DbScaffolder.Postgres;
using DbScaffolder.SqlServer;
using DbScaffolder.Configuration;

namespace DbScaffolder.Tests.Model;

[Category("Unit")]
public sealed class ArchitectureTests
{
    [Test]
    public async Task Core_DoesNotReferenceSqlClient_ThrowsOrReportsExpectedFailure()
    {
        var references = typeof(DbObject).Assembly
            .GetReferencedAssemblies()
            .Select(assembly => assembly.Name ?? string.Empty)
            .ToList();

        await Assert.That(typeof(DbObject).Assembly.GetName().Name).IsEqualTo("DbScaffolder.Core");
        await Assert.That(references.Any(name => name.StartsWith("Microsoft.Data.SqlClient", StringComparison.Ordinal))).IsFalse();
        await Assert.That(references.Any(name => name.StartsWith("System.Data.SqlClient", StringComparison.Ordinal))).IsFalse();
        await Assert.That(references).DoesNotContain("DbScaffolder.SqlServer");
        await Assert.That(references).DoesNotContain("DbScaffolder.Postgres");
        await Assert.That(references).DoesNotContain(typeof(ManifestLoader).Assembly.GetName().Name!);
    }

    [Test]
    public async Task Providers_ReferenceCoreAndNotTheExecutable_ReturnsExpectedResult()
    {
        var coreName = typeof(DbObject).Assembly.GetName().Name!;
        var executableName = typeof(ManifestLoader).Assembly.GetName().Name!;
        var sqlServerReferences = typeof(SqlServerProvider).Assembly
            .GetReferencedAssemblies()
            .Select(assembly => assembly.Name)
            .ToList();
        var postgresReferences = typeof(PostgresProvider).Assembly
            .GetReferencedAssemblies()
            .Select(assembly => assembly.Name)
            .ToList();

        await Assert.That(sqlServerReferences).Contains(coreName);
        await Assert.That(sqlServerReferences).DoesNotContain(executableName);
        await Assert.That(postgresReferences).Contains(coreName);
        await Assert.That(postgresReferences).DoesNotContain(executableName);
    }
}
