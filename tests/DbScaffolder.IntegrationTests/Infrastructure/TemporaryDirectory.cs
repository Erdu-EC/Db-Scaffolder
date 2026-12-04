namespace DbScaffolder.IntegrationTests.Infrastructure;

internal sealed class TemporaryDirectory : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

    public string Path => _directory.FullName;

    public void Dispose()
    {
        _directory.Delete(recursive: true);
    }
}
