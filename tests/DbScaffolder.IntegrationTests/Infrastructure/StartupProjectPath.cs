namespace DbScaffolder.IntegrationTests.Infrastructure;

internal static class StartupProjectPath
{
    public static string Fixture
    {
        get
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
                 directory is not null;
                 directory = directory.Parent)
            {
                var projectPath = Path.Combine(
                    directory.FullName,
                    "tests",
                    "DbScaffolder.StartupFixture",
                    "DbScaffolder.StartupFixture.csproj");

                if (File.Exists(projectPath))
                {
                    return projectPath;
                }
            }

            throw new DirectoryNotFoundException("Could not locate the startup-project fixture.");
        }
    }
}
