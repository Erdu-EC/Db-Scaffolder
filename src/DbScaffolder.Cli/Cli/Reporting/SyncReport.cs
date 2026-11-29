using DbScaffolder.Output;

namespace DbScaffolder.Cli.Reporting;

/// <summary>
/// Resultado de <c>check</c> y <c>extract</c> en la salida estándar: <c>+</c> verde, <c>~</c> amarillo, <c>-</c> rojo.
/// </summary>
internal sealed class SyncReport
{
    private readonly TextWriter _output;
    private readonly ConsoleStyle _style;

    public SyncReport(TextWriter output, ConsoleStyle style)
    {
        _output = output;
        _style = style;
    }

    public void WriteUpToDate(int scriptCount, string outputDirectory)
    {
        _output.WriteLine(_style.Green($"Up to date: {scriptCount} scripts in {outputDirectory}."));
    }

    public void WriteDifferences(ComparedTarget compared)
    {
        _output.WriteLine(_style.Red($"{compared.Target.Directory} differs from the reference database:"));
        WriteChanges(compared.Changes);
    }

    /// <summary>
    /// Lo que <c>extract</c> escribió en la carpeta; nada si estaba vacía y sin cambios.
    /// </summary>
    public void WriteWritten(ComparedTarget compared)
    {
        var changes = compared.Changes;

        if (compared.Target.Scripts.Count == 0 && !changes.HasChanges)
        {
            return;
        }

        _output.WriteLine(
            $"Wrote {compared.Target.Directory}: {Count(changes.Added.Count, "added", _style.Green)}, "
            + $"{Count(changes.Updated.Count, "updated", _style.Yellow)}, "
            + $"{Count(changes.Removed.Count, "removed", _style.Red)}, "
            + $"{compared.Target.Scripts.Count} scripts in total.");
        WriteChanges(changes);
    }

    /// <summary>
    /// <c>3 added</c> en color si hay cambios; sin cambios queda sin color.
    /// </summary>
    private static string Count(int count, string label, Func<string, string> color)
    {
        var text = $"{count} {label}";
        return count > 0 ? color(text) : text;
    }

    private void WriteChanges(OutputChanges changes)
    {
        foreach (var path in changes.Added)
        {
            _output.WriteLine(_style.Green($"  + {path}"));
        }

        foreach (var path in changes.Updated)
        {
            _output.WriteLine(_style.Yellow($"  ~ {path}"));
        }

        foreach (var path in changes.Removed)
        {
            _output.WriteLine(_style.Red($"  - {path}"));
        }
    }
}
