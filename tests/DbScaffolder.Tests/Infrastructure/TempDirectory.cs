namespace DbScaffolder.Tests.Infrastructure;

public sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"DbScaffolder-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Write(string relativePath, string content)
    {
        var path = System.IO.Path.Combine(Path, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    public string Read(string relativePath)
    {
        return File.ReadAllText(System.IO.Path.Combine(Path, relativePath));
    }

    public bool Exists(string relativePath)
    {
        return File.Exists(System.IO.Path.Combine(Path, relativePath))
            || Directory.Exists(System.IO.Path.Combine(Path, relativePath));
    }

    public void Dispose()
    {
        Directory.Delete(Path, recursive: true);
    }
}
