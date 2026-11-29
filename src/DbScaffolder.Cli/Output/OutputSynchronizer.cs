using System.Text;
using DbScaffolder.Scripting;

namespace DbScaffolder.Output;

/// <param name="Unmanaged">
/// <c>.sql</c> del directorio que no generó la herramienta (sin <see cref="ScriptBuilder.Marker"/>). Nunca se tocan.
/// </param>
internal sealed record OutputChanges(
    IReadOnlyList<string> Added,
    IReadOnlyList<string> Updated,
    IReadOnlyList<string> Removed,
    IReadOnlyList<string> Unmanaged
)
{
    public bool HasChanges => Added.Count > 0 || Updated.Count > 0 || Removed.Count > 0;
}

/// <summary>
/// Compara y sincroniza el directorio de salida con los scripts generados. Solo borra archivos que llevan la marca
/// de generado.
/// </summary>
internal static class OutputSynchronizer
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static OutputChanges Compare(string outputDirectory, IReadOnlyList<GeneratedScript> scripts)
    {
        var expected = scripts.ToDictionary(script => script.RelativePath, StringComparer.Ordinal);
        var existing = ListSqlFiles(outputDirectory);
        var added = new List<string>();
        var updated = new List<string>();
        var removed = new List<string>();
        var unmanaged = new List<string>();

        foreach (var script in scripts)
        {
            var path = FullPath(outputDirectory, script.RelativePath);

            if (!File.Exists(path))
            {
                added.Add(script.RelativePath);
            }
            else if (!SameContent(File.ReadAllText(path), script.Content))
            {
                updated.Add(script.RelativePath);
            }
        }

        foreach (var relativePath in existing.Where(path => !expected.ContainsKey(path)))
        {
            if (IsGenerated(FullPath(outputDirectory, relativePath)))
            {
                removed.Add(relativePath);
            }
            else
            {
                unmanaged.Add(relativePath);
            }
        }

        return new OutputChanges(added, updated, removed, unmanaged);
    }

    public static void Apply(string outputDirectory, IReadOnlyList<GeneratedScript> scripts, OutputChanges changes)
    {
        var byPath = scripts.ToDictionary(script => script.RelativePath, StringComparer.Ordinal);

        foreach (var relativePath in changes.Added.Concat(changes.Updated))
        {
            var path = FullPath(outputDirectory, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, byPath[relativePath].Content, Utf8NoBom);
        }

        foreach (var relativePath in changes.Removed)
        {
            File.Delete(FullPath(outputDirectory, relativePath));
        }

        if (changes.Removed.Count > 0)
        {
            DeleteEmptyDirectories(outputDirectory);
        }
    }

    private static List<string> ListSqlFiles(string outputDirectory)
    {
        if (!Directory.Exists(outputDirectory))
        {
            return [];
        }

        return
        [
            .. Directory
                .EnumerateFiles(outputDirectory, "*.sql", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(outputDirectory, path).Replace('\\', '/'))
                .Order(StringComparer.Ordinal)
        ];
    }

    private static bool IsGenerated(string path)
    {
        using var reader = new StreamReader(path);
        var firstLine = reader.ReadLine();
        return firstLine is not null
            && firstLine.TrimStart('﻿').StartsWith(ScriptBuilder.Marker, StringComparison.Ordinal);
    }

    /// <summary>
    /// Ignora CRLF/LF: git en Windows puede convertir los fines de línea al hacer checkout.
    /// </summary>
    private static bool SameContent(string current, string expected)
    {
        return string.Equals(
            current.TrimStart('﻿').Replace("\r\n", "\n", StringComparison.Ordinal),
            expected,
            StringComparison.Ordinal);
    }

    private static string FullPath(string outputDirectory, string relativePath)
    {
        return Path.Combine(outputDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar));
    }

    private static void DeleteEmptyDirectories(string outputDirectory)
    {
        var directories = Directory
            .EnumerateDirectories(outputDirectory, "*", SearchOption.AllDirectories)
            .OrderByDescending(path => path.Length);

        foreach (var directory in directories)
        {
            if (!Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }
    }
}
