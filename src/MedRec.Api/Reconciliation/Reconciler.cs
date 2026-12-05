using System.Globalization;
using MedRec.Api.Fhir;

namespace MedRec.Api.Reconciliation;

public sealed record Issue(string Kind, Severity Severity, string Message, string Suggestion, IReadOnlyList<string> Ingredients);

public sealed record MedicationRow(
    string Ingredient,
    string? DrugClass,
    string Status,
    IReadOnlyList<MedEntry> Entries,
    IReadOnlyList<Issue> Issues);

public sealed record SourceSummary(string Label, SourceRole Role, int Medications);

public sealed record ReconReport(
    DateOnly AsOf,
    IReadOnlyList<SourceSummary> Sources,
    IReadOnlyList<MedicationRow> Rows,
    IReadOnlyList<Issue> CrossIssues,
    IReadOnlyDictionary<Severity, int> IssueCounts);

/// <summary>
/// Compares a medication plan (admission or discharge orders) with what the patient was actually
/// taking. It flags differences for a clinician to resolve and never decides which source is right.
/// </summary>
public static class Reconciler
{
    public static ReconReport Run(IReadOnlyList<MedEntry> entries, IReadOnlyList<SourceSummary> sources, DrugCatalog catalog, DateOnly asOf)
    {
        var historySources = sources.Where(s => s.Role == SourceRole.History).Select(s => s.Label).ToList();

        var rows = entries
            .Where(e => e.Ingredient.Length > 0)
            .GroupBy(e => e.Ingredient, StringComparer.OrdinalIgnoreCase)
            .Select(g => BuildRow(g.Key, g.ToList(), historySources, catalog))
            .OrderBy(r => r.Issues.Count == 0 ? 1 : 0)
            .ThenBy(r => r.Issues.Count == 0 ? Severity.Info : r.Issues.Min(i => i.Severity))
            .ThenBy(r => r.Ingredient, StringComparer.Ordinal)
            .ToList();

        var cross = CrossChecks(rows, catalog);
        var counts = rows.SelectMany(r => r.Issues).Concat(cross)
            .GroupBy(i => i.Severity)
            .ToDictionary(g => g.Key, g => g.Count());

        return new ReconReport(asOf, sources, rows, cross, counts);
    }

    private static MedicationRow BuildRow(string ingredient, List<MedEntry> entries, List<string> historySources, DrugCatalog catalog)
    {
        var issues = new List<Issue>();
        var highAlert = catalog.IsHighAlert(ingredient);
        var name = Title(ingredient);
        var plan = entries.Where(e => e.Role == SourceRole.Plan).ToList();
        var planActive = plan.Where(e => e.Active).ToList();
        var history = entries.Where(e => e.Role == SourceRole.History).ToList();
        var historyActive = history.Where(e => e.Active).ToList();
        string[] ing = [ingredient];

        if (historyActive.Count > 0 && plan.Count == 0)
        {
            var prnOnly = historyActive.All(e => e.AsNeeded);
            issues.Add(new Issue(
                "NotInPlan",
                highAlert ? Severity.High : prnOnly ? Severity.Low : Severity.Medium,
                $"{name} is in {Join(historyActive.Select(e => e.Source))} but not in the plan.",
                highAlert
                    ? "Decide whether to continue or stop it, and document the decision. Leaving it out by accident is a known cause of harm."
                    : "Ask the patient whether they still take it, then continue or stop it on purpose.",
                ing));
        }

        if (planActive.Count > 0 && historyActive.Count == 0 && history.Count == 0)
        {
            issues.Add(new Issue(
                "NewInPlan",
                Severity.Info,
                $"{name} is new in the plan and not in any history source.",
                "Confirm it is intended and that the patient knows how to take it.",
                ing));
        }

        if (plan.Count > 0 && planActive.Count == 0 && historyActive.Count > 0)
        {
            issues.Add(new Issue(
                "StoppedButStillTaken",
                highAlert ? Severity.High : Severity.Medium,
                $"{name} is {plan[0].Status} in the plan but {Join(historyActive.Select(e => e.Source))} still shows it as current.",
                "Tell the patient and the pharmacy it was stopped, and cancel remaining refills.",
                ing));
        }

        CompareDoses(name, ing, planActive, historyActive, highAlert, issues);

        var routes = planActive.Concat(historyActive).Select(e => e.Route).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (routes.Count > 1)
        {
            issues.Add(new Issue("RouteMismatch", Severity.Medium, $"{name} has different routes: {string.Join(", ", routes)}.", "Confirm the intended route.", ing));
        }

        var active = planActive.Count + historyActive.Count > 0;
        var allSourcesAgree = issues.Count == 0 && planActive.Count > 0 && historySources.All(s => historyActive.Any(e => e.Source == s));
        var status = !active ? "Inactive everywhere"
            : allSourcesAgree ? "Consistent"
            : issues.Count == 0 ? "No conflicts"
            : "Needs review";

        return new MedicationRow(ingredient, catalog.ClassOf(ingredient), status, entries, issues);
    }

    private static void CompareDoses(string name, string[] ing, List<MedEntry> planActive, List<MedEntry> historyActive, bool highAlert, List<Issue> issues)
    {
        var scheduled = planActive.Concat(historyActive).Where(e => e.DailyDoseMg is not null).ToList();
        if (scheduled.Count < 2)
        {
            return;
        }

        var doses = scheduled.Select(e => e.DailyDoseMg!.Value).Distinct().ToList();
        if (doses.Count > 1)
        {
            var detail = string.Join("; ", scheduled.Select(e => $"{e.Source} {Mg(e.DailyDoseMg!.Value)} mg/day"));
            var planVsHistory = planActive.Any(e => e.DailyDoseMg is not null) && historyActive.Any(e => e.DailyDoseMg is not null);
            issues.Add(new Issue(
                planVsHistory ? "DoseChanged" : "HistoryDisagrees",
                highAlert ? Severity.High : Severity.Medium,
                $"{name} daily dose differs: {detail}.",
                planVsHistory
                    ? "Confirm the change is intended and tell the patient the new dose."
                    : "Ask the patient which dose they actually take.",
                ing));
            return;
        }

        var strengths = scheduled.Select(e => e.StrengthMg).OfType<decimal>().Distinct().ToList();
        if (strengths.Count > 1)
        {
            issues.Add(new Issue(
                "SameDoseDifferentStrength",
                Severity.Low,
                $"{name} adds up to {Mg(doses[0])} mg/day everywhere, but with different tablet strengths ({string.Join(", ", strengths.Select(s => $"{Mg(s)} mg"))}).",
                "Make sure the patient is not taking both strengths.",
                ing));
        }
    }

    private static List<Issue> CrossChecks(IReadOnlyList<MedicationRow> rows, DrugCatalog catalog)
    {
        var issues = new List<Issue>();
        var activeRows = rows.Where(r => r.Entries.Any(e => e.Active)).ToList();

        foreach (var group in activeRows.Where(r => r.DrugClass is not null).GroupBy(r => r.DrugClass!).Where(g => g.Count() > 1))
        {
            var names = group.Select(r => r.Ingredient).OrderBy(n => n, StringComparer.Ordinal).ToList();
            var highAlert = catalog.IsHighAlert(names[0]);
            issues.Add(new Issue(
                "TherapeuticDuplication",
                highAlert ? Severity.High : Severity.Medium,
                $"Two {group.Key.ToLowerInvariant()}s are active across sources: {Join(names.Select(Title))}.",
                "Confirm which one the patient should take and stop the other everywhere.",
                names));
        }

        foreach (var rule in catalog.PairRules)
        {
            var first = activeRows.Where(r => string.Equals(r.DrugClass, rule.Classes[0], StringComparison.OrdinalIgnoreCase)).ToList();
            var second = activeRows.Where(r => string.Equals(r.DrugClass, rule.Classes[1], StringComparison.OrdinalIgnoreCase)).ToList();
            if (first.Count == 0 || second.Count == 0)
            {
                continue;
            }

            var names = first.Concat(second).Select(r => r.Ingredient).ToList();
            issues.Add(new Issue(
                "ClassCombination",
                rule.Severity,
                $"{rule.Reason}: {Join(names.Select(Title))}.",
                "Review whether the combination is intended.",
                names));
        }

        return issues.OrderBy(i => i.Severity).ThenBy(i => i.Kind, StringComparer.Ordinal).ToList();
    }

    private static string Title(string s) => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s);

    private static string Mg(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Join(IEnumerable<string> items)
    {
        var list = items.Distinct().ToList();
        return list.Count <= 1 ? string.Concat(list) : $"{string.Join(", ", list[..^1])} and {list[^1]}";
    }
}
