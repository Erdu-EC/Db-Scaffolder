using DbScaffolder.Application;
using DbScaffolder.Model;
using DbScaffolder.Planning;

namespace DbScaffolder.Cli.Reporting;

/// <summary>
/// Texto del plan en la salida estándar: base de referencia, resumen, orden de creación, claves foráneas omitidas,
/// referencias sin resolver y semillas.
/// </summary>
internal sealed class PlanReport
{
    private readonly TextWriter _output;

    public PlanReport(TextWriter output)
    {
        _output = output;
    }

    public void WriteHeader(PlanOutcome outcome)
    {
        _output.WriteLine($"Reference database: {outcome.DatabaseName} ({outcome.DataSource})");
    }

    public void WriteSummary(ScaffoldPlan plan)
    {
        var ordered = plan.Ordered;
        var roots = plan.Selection.Objects.Count(selected => selected.IsRoot);
        var byKind = ordered
            .GroupBy(obj => obj.Kind)
            .OrderBy(group => group.Key.Rank())
            .Select(group => $"{group.Count()} {group.Key.Category()}");

        _output.WriteLine(
            $"Selected {ordered.Count} objects ({roots} declared objects, {ordered.Count - roots} dependencies): "
            + string.Join(", ", byKind));
    }

    public void WritePlan(ScaffoldPlan plan, DatabaseCatalog catalog)
    {
        _output.WriteLine();
        _output.WriteLine("Creation order:");

        foreach (var obj in plan.Ordered)
        {
            var selected = plan.Selection.Get(obj.Id);
            var reason = selected.Reason switch
            {
                SelectionReason.Root => "declared",
                SelectionReason.ReferencedBy => $"referenced by {selected.Origin!.Name}",
                SelectionReason.TriggerOf => $"trigger of {selected.Origin!.Name}",
                SelectionReason.ParentOf => $"parent of trigger {selected.Origin!.Name}",
                _ => $"foreign key from {selected.Origin!.Name}"
            };
            _output.WriteLine($"  {obj.Name,-60} {obj.Kind.Describe(),-22} {reason}");
        }

        var omitted = plan.OmittedForeignKeys;

        if (omitted.Count > 0)
        {
            _output.WriteLine();
            _output.WriteLine($"Omitted foreign keys ({omitted.Count}), the referenced table is not generated:");

            foreach (var edge in omitted)
            {
                _output.WriteLine(
                    $"  {catalog.Get(edge.Parent).Name}.{edge.Name} -> {catalog.Get(edge.Referenced).Name}");
            }
        }

        var unresolved = plan.Ordered
            .SelectMany(obj => catalog.GetUnresolvedReferences(obj.Id).Select(name => (obj.Name, Reference: name)))
            .ToList();

        if (unresolved.Count > 0)
        {
            _output.WriteLine();
            _output.WriteLine(
                $"Unresolved references ({unresolved.Count}): names the code uses that are not database objects "
                + "(temp tables, CTEs, aliases) or that no longer exist:");

            foreach (var (name, reference) in unresolved)
            {
                _output.WriteLine($"  {name} -> {reference}");
            }
        }
    }

    public void WriteSeedPlan(IReadOnlyList<SeedTableCount> counts)
    {
        if (counts.Count == 0)
        {
            return;
        }

        _output.WriteLine();
        _output.WriteLine("Seed data (insertion order):");

        foreach (var count in counts)
        {
            _output.WriteLine($"  {count.Table.Name,-60} {count.Rows} rows");
        }
    }

    /// <summary>
    /// <c>Seed data: N rows from M tables.</c>; no escribe nada si no hay tablas semilla.
    /// </summary>
    public void WriteSeedSummary(SeedSummary seeds)
    {
        if (seeds.Tables > 0)
        {
            _output.WriteLine($"Seed data: {seeds.Rows} rows from {seeds.TablesWithRows} tables.");
        }
    }

    /// <summary>
    /// Aviso de las claves foráneas que no se generaron; no escribe nada si no hay.
    /// </summary>
    public void WriteOmittedForeignKeysNotice(ScaffoldPlan plan)
    {
        if (plan.OmittedForeignKeys.Count > 0)
        {
            _output.WriteLine(
                $"Omitted {plan.OmittedForeignKeys.Count} foreign keys to tables outside the selection (see 'plan').");
        }
    }
}
