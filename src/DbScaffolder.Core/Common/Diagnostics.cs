namespace DbScaffolder.Common;

internal enum DiagnosticSeverity
{
    Warning
}

internal sealed record Diagnostic(DiagnosticSeverity Severity, string Message);

/// <summary>
/// Colector único de avisos: las etapas lo reciben por parámetro y agregan en el orden en que ocurren.
/// No deduplica; quien imprime decide (<see cref="DistinctMessages"/>).
/// </summary>
internal sealed class Diagnostics
{
    private readonly List<Diagnostic> _items = [];

    public IReadOnlyList<Diagnostic> Items
    {
        get
        {
            return _items;
        }
    }

    public void Warning(string message)
    {
        _items.Add(new Diagnostic(DiagnosticSeverity.Warning, message));
    }

    public void AddRange(Diagnostics other)
    {
        _items.AddRange(other._items);
    }

    /// <summary>
    /// Mensajes de la severidad pedida, en orden de aparición y sin repetidos (comparación ordinal).
    /// </summary>
    public IReadOnlyList<string> DistinctMessages(DiagnosticSeverity severity)
    {
        return _items
            .Where(item => item.Severity == severity)
            .Select(item => item.Message)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}
