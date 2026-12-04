using DbScaffolder.Common;
using DbScaffolder.Configuration;
using DbScaffolder.SqlServer;
using Microsoft.Data.SqlClient;

namespace DbScaffolder.Tests.Configuration;

[Category("Unit")]
public sealed class ConnectionStringResolverTests
{
    [Test]
    public async Task Resolve_ExpandsPercentVariablesFromTheInjectedEnvironment_PreservesExpectedState()
    {
        var resolver = new ConnectionStringResolver(name => name == "REF_PASSWORD" ? "s3cret" : null);

        var resolved = resolver.Resolve(Manifest("Server=ref;Database=Ref;User Id=u;Password=%REF_PASSWORD%"), ".");

        await Assert.That(new SqlConnectionStringBuilder(resolved).Password).IsEqualTo("s3cret");
    }

    [Test]
    public async Task Resolve_LeavesUndefinedVariablesUntouched_PreservesExpectedState()
    {
        var resolver = new ConnectionStringResolver(_ => null);

        var resolved = resolver.Resolve(Manifest("Server=ref;Database=Ref;Application Name=100%done%"), ".");

        await Assert.That(new SqlConnectionStringBuilder(resolved).ApplicationName).IsEqualTo("100%done%");
    }

    [Test]
    public async Task Resolve_NamedConnectionStringFromEnvironmentDoesNotRequireStartupProject_ReturnsExpectedResult()
    {
        var manifest = Manifest("Name=Fixture");

        var resolved = new ConnectionStringResolver(
            name => name == "ConnectionStrings__Fixture" ? "Server=env;Database=E" : null)
            .Resolve(manifest, ".");

        await Assert.That(new SqlConnectionStringBuilder(resolved).DataSource).IsEqualTo("env");
    }

    [Test]
    public async Task Resolve_NamedConnectionStringWithoutEnvironmentOrStartupProject_ExplainsMissingStartupProject()
    {
        var exception = Assert.Throws<ConfigurationException>(
            () => new ConnectionStringResolver(_ => null).Resolve(Manifest("Name=Fixture"), "."));

        await Assert.That(exception.Message).Contains("requires 'startupProject'");
    }

    [Test]
    public async Task Resolve_ForcesReadOnlyIntent_PreservesExpectedState()
    {
        var resolved = SqlServerProvider.ReadOnlyConnectionString("Server=ref;Database=Ref");

        await Assert.That(new SqlConnectionStringBuilder(resolved).ApplicationIntent).IsEqualTo(ApplicationIntent.ReadOnly);
    }

    [Test]
    public async Task SqlServerProvider_RejectsAnInvalidConnectionString_ThrowsOrReportsExpectedFailure()
    {
        var exception = Assert.Throws<ConfigurationException>(
            () => SqlServerProvider.ReadOnlyConnectionString("NotAKeyword=1"));

        await Assert.That(exception.Message).Contains("Invalid connection string");
    }

    private static ScaffoldManifest Manifest(string connectionString, string? startupProject = null)
    {
        return new ScaffoldManifest
        {
            DatabaseEngine = "SqlServer",
            ConnectionString = connectionString,
            OutputDir = "out",
            StartupProject = startupProject
        };
    }
}
