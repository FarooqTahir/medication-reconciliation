using System.Text.Json;

namespace MedRec.Api.Reconciliation;

public enum Severity
{
    High,
    Medium,
    Low,
    Info,
}

public sealed record PairRule(string[] Classes, Severity Severity, string Reason);

/// <summary>
/// Drug classes and pair rules loaded from drug-classes.json. The shipped table is a small
/// example for the demo, not a clinical knowledge base; a real deployment would map RxNorm
/// ingredients to classes from a licensed source.
/// </summary>
public sealed class DrugCatalog(Dictionary<string, string> classes, HashSet<string> highAlertClasses, IReadOnlyList<PairRule> pairRules)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public IReadOnlyList<PairRule> PairRules { get; } = pairRules;

    public static DrugCatalog Load(string path)
    {
        var file = JsonSerializer.Deserialize<CatalogFile>(File.ReadAllText(path), Json)
            ?? throw new InvalidOperationException($"{path} is empty.");
        return new DrugCatalog(
            new Dictionary<string, string>(file.Classes, StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(file.HighAlertClasses, StringComparer.OrdinalIgnoreCase),
            file.PairRules);
    }

    public string? ClassOf(string ingredient) => classes.GetValueOrDefault(ingredient);

    public bool IsHighAlert(string ingredient) => ClassOf(ingredient) is { } c && highAlertClasses.Contains(c);

    private sealed record CatalogFile(Dictionary<string, string> Classes, string[] HighAlertClasses, List<PairRule> PairRules);
}
