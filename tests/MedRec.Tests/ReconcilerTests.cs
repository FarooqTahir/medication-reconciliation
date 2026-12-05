using MedRec.Api.Reconciliation;

namespace MedRec.Tests;

public class ReconcilerTests
{
    private static MedicationRow Row(ReconReport report, string ingredient) => report.Rows.Single(r => r.Ingredient == ingredient);

    private static string[] Kinds(MedicationRow row) => row.Issues.Select(i => $"{i.Severity}:{i.Kind}").ToArray();

    [Fact]
    public void Sample_counts_match_the_planted_problems()
    {
        var counts = Support.Sample().IssueCounts;

        Assert.Equal(4, counts[Severity.High]);
        Assert.Equal(3, counts[Severity.Medium]);
        Assert.Equal(2, counts[Severity.Low]);
        Assert.Equal(1, counts[Severity.Info]);
    }

    [Fact]
    public void Sample_flags_each_medication_as_designed()
    {
        var report = Support.Sample();

        Assert.Equal(new[] { "High:NotInPlan" }, Kinds(Row(report, "warfarin")));
        Assert.Equal(new[] { "Medium:DoseChanged" }, Kinds(Row(report, "lisinopril")));
        Assert.Equal(new[] { "Medium:StoppedButStillTaken" }, Kinds(Row(report, "omeprazole")));
        Assert.Equal(new[] { "Low:SameDoseDifferentStrength" }, Kinds(Row(report, "metformin")));
        Assert.Equal(new[] { "Info:NewInPlan" }, Kinds(Row(report, "apixaban")));
        Assert.Equal("Consistent", Row(report, "atorvastatin").Status);
        Assert.Equal("Inactive everywhere", Row(report, "amoxicillin").Status);
    }

    [Fact]
    public void Sample_finds_the_three_combinations_across_sources()
    {
        var cross = Support.Sample().CrossIssues.Select(i => $"{i.Kind}:{string.Join("+", i.Ingredients.OrderBy(x => x))}").OrderBy(x => x).ToArray();

        Assert.Equal(new[]
        {
            "ClassCombination:apixaban+ibuprofen+warfarin",
            "ClassCombination:lisinopril+losartan",
            "TherapeuticDuplication:apixaban+warfarin",
        }, cross);
    }

    [Fact]
    public void Matches_a_coded_order_to_free_text_from_the_patient()
    {
        var report = Support.Run(
            Support.Bundle(Support.Request("r1", "Lisinopril 10 MG Oral Tablet")),
            Support.Bundle(Support.Statement("s1", "lisinopril 10mg tablet")));

        var row = Assert.Single(report.Rows);
        Assert.Equal("Consistent", row.Status);
        Assert.Equal(2, row.Entries.Count);
    }

    [Fact]
    public void Compares_daily_dose_not_tablet_count()
    {
        var report = Support.Run(
            Support.Bundle(Support.Request("r1", "Metoprolol 25 MG Oral Tablet", dose: 2, frequency: 2)),
            Support.Bundle(Support.Statement("s1", "metoprolol 50 mg tablet", dose: 1, frequency: 2)));

        Assert.Equal(new[] { "Low:SameDoseDifferentStrength" }, Kinds(Row(report, "metoprolol")));
        Assert.Equal(100m, Row(report, "metoprolol").Entries[0].DailyDoseMg);
    }

    [Fact]
    public void A_high_alert_dose_change_is_high_severity()
    {
        var report = Support.Run(
            Support.Bundle(Support.Request("r1", "Warfarin Sodium 5 MG Oral Tablet")),
            Support.Bundle(Support.Statement("s1", "warfarin 7.5 mg tablet")));

        Assert.Equal(new[] { "High:DoseChanged" }, Kinds(Row(report, "warfarin")));
    }

    [Fact]
    public void An_as_needed_medication_missing_from_the_plan_is_low_severity()
    {
        var report = Support.Run(
            Support.Bundle(Support.Request("r1", "Atorvastatin 40 MG Oral Tablet")),
            Support.Bundle(Support.Statement("s1", "naproxen 220 mg tablet", prn: true)));

        Assert.Equal(new[] { "Low:NotInPlan" }, Kinds(Row(report, "naproxen")));
    }

    [Fact]
    public void Two_history_sources_that_disagree_are_flagged_even_without_a_plan_entry()
    {
        var report = Support.Run(
            Support.Bundle(Support.Request("r1", "Atorvastatin 40 MG Oral Tablet")),
            Support.Bundle(Support.Statement("s1", "simvastatin 20 mg tablet")),
            Support.Bundle(Support.Statement("s2", "simvastatin 40 mg tablet")));

        Assert.Contains("Medium:HistoryDisagrees", Kinds(Row(report, "simvastatin")));
        Assert.Contains(report.CrossIssues, i => i.Kind == "TherapeuticDuplication" && i.Severity == Severity.Medium);
    }

    [Fact]
    public void An_old_fill_no_longer_counts_as_current()
    {
        var report = Support.Run(
            Support.Bundle(Support.Request("r1", "Atorvastatin 40 MG Oral Tablet")),
            Support.Bundle(Support.Dispense("d1", "Omeprazole 20 MG Delayed Release Oral Capsule", "2026-08-01")));

        var row = Row(report, "omeprazole");
        Assert.Empty(row.Issues);
        Assert.Equal("Inactive everywhere", row.Status);
    }

    [Fact]
    public void Flags_a_different_route()
    {
        var report = Support.Run(
            Support.Bundle(Support.Request("r1", "Morphine 10 MG Tablet", route: "Oral")),
            Support.Bundle(Support.Statement("s1", "morphine 10 mg", route: "Intravenous")));

        Assert.Contains("Medium:RouteMismatch", Kinds(Row(report, "morphine")));
    }
}
