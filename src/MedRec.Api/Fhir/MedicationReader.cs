using System.Globalization;
using System.Text.Json.Nodes;
using MedRec.Api.Reconciliation;

namespace MedRec.Api.Fhir;

public enum SourceRole
{
    /// <summary>The medication plan being checked, such as admission or discharge orders.</summary>
    Plan,

    /// <summary>What the patient was actually taking: pharmacy fills, patient report, prior records.</summary>
    History,
}

public sealed record MedEntry(
    string Source,
    SourceRole Role,
    string Reference,
    string ResourceType,
    string Display,
    string? RxNormCode,
    string Ingredient,
    decimal? StrengthMg,
    bool ExtendedRelease,
    string Status,
    bool Active,
    bool AsNeeded,
    decimal? DosesPerDay,
    decimal? DailyDoseMg,
    string? Route,
    string? Instructions,
    DateOnly? Date);

/// <summary>
/// Turns MedicationRequest, MedicationStatement and MedicationDispense resources into
/// comparable entries: ingredient, daily dose in mg, route and whether the medication is active.
/// </summary>
public static class MedicationReader
{
    private const string RxNorm = "http://www.nlm.nih.gov/research/umls/rxnorm";

    /// <summary>A fill counts as current until its days supply plus this many days has passed.</summary>
    public const int DispenseGraceDays = 30;

    public static IReadOnlyList<MedEntry> Read(JsonNode? bundle, string source, SourceRole role, DateOnly asOf)
    {
        if (bundle?["resourceType"]?.GetValue<string>() != "Bundle")
        {
            throw new FormatException($"Source '{source}' is not a FHIR Bundle.");
        }

        var entries = new List<MedEntry>();
        foreach (var resource in (bundle["entry"] as JsonArray ?? []).Select(e => e?["resource"]).OfType<JsonObject>())
        {
            var type = Str(resource, "resourceType");
            if (type is not ("MedicationRequest" or "MedicationStatement" or "MedicationDispense"))
            {
                continue;
            }

            var concept = resource["medicationCodeableConcept"];
            var coding = (concept?["coding"] as JsonArray)?.OfType<JsonObject>().ToList() ?? [];
            var display = Str(concept, "text")
                ?? coding.Select(c => Str(c, "display")).FirstOrDefault(d => d is not null)
                ?? throw new FormatException($"{type}/{Str(resource, "id")} in '{source}' has no medication name.");
            var rxnorm = coding.FirstOrDefault(c => Str(c, "system") == RxNorm) is { } rx ? Str(rx, "code") : null;

            var dosage = type == "MedicationStatement" ? First(resource, "dosage") : First(resource, "dosageInstruction");
            var product = DrugText.Parse(display);
            var asNeeded = dosage?["asNeededBoolean"] is JsonValue prn && prn.TryGetValue<bool>(out var isPrn) && isPrn;
            var perDay = DosesPerDay(dosage);
            var doseUnits = Num(First(dosage, "doseAndRate")?["doseQuantity"]?["value"]);
            decimal? dailyMg = !asNeeded && perDay is not null && doseUnits is not null && product.StrengthMg is not null
                ? product.StrengthMg * doseUnits * perDay
                : null;

            var status = Str(resource, "status") ?? "unknown";
            var date = ParseDate(Str(resource, "authoredOn") ?? Str(resource, "whenHandedOver") ?? Str(resource, "effectiveDateTime"));

            entries.Add(new MedEntry(
                source,
                role,
                $"{type}/{Str(resource, "id")}",
                type,
                display,
                rxnorm,
                product.Ingredient,
                product.StrengthMg,
                product.ExtendedRelease,
                status,
                IsActive(type, status, resource, date, asOf),
                asNeeded,
                perDay,
                dailyMg is null ? null : Math.Round(dailyMg.Value, 3),
                Str(First(dosage?["route"], "coding"), "display") ?? Str(dosage?["route"], "text"),
                Str(dosage, "text"),
                date));
        }

        return entries;
    }

    private static bool IsActive(string type, string status, JsonObject resource, DateOnly? date, DateOnly asOf) => type switch
    {
        "MedicationRequest" => status is "active" or "on-hold" or "draft",
        "MedicationStatement" => status is "active" or "intended" or "recorded",
        "MedicationDispense" => status == "completed" && date is { } handed
            && handed.AddDays((int)(Num(resource["daysSupply"]?["value"]) ?? 30) + DispenseGraceDays) >= asOf,
        _ => false,
    };

    /// <summary>Doses per day from timing.repeat: frequency per period, in hours, days or weeks.</summary>
    private static decimal? DosesPerDay(JsonNode? dosage)
    {
        var repeat = dosage?["timing"]?["repeat"];
        var frequency = Num(repeat?["frequency"]);
        var period = Num(repeat?["period"]) ?? 1;
        if (frequency is null || period <= 0)
        {
            return null;
        }

        var periodInDays = Str(repeat, "periodUnit") switch
        {
            "h" => period / 24m,
            "d" => period,
            "wk" => period * 7m,
            _ => (decimal?)null,
        };

        return periodInDays is null ? null : Math.Round(frequency.Value / periodInDays.Value, 4);
    }

    /// <summary>Reads a JSON number whether it was parsed from text or built in code as an int, long or double.</summary>
    private static decimal? Num(JsonNode? node) => node switch
    {
        JsonValue v when v.TryGetValue<decimal>(out var d) => d,
        JsonValue v when v.TryGetValue<int>(out var i) => i,
        JsonValue v when v.TryGetValue<long>(out var l) => l,
        JsonValue v when v.TryGetValue<double>(out var x) => (decimal)x,
        _ => null,
    };

    private static JsonNode? First(JsonNode? node, string property) => (node?[property] as JsonArray)?.FirstOrDefault();

    private static string? Str(JsonNode? node, string property) =>
        node?[property] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static DateOnly? ParseDate(string? value) =>
        value is not null && value.Length >= 10 && DateOnly.TryParseExact(value[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d
            : null;
}
