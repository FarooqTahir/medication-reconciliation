using System.Text.Json.Nodes;
using MedRec.Api.Endpoints;
using MedRec.Api.Fhir;
using MedRec.Api.Reconciliation;

namespace MedRec.Tests;

internal static class Support
{
    public static readonly DateOnly AsOf = new(2026, 12, 5);

    public static DrugCatalog Catalog => DrugCatalog.Load(Path.Combine(AppContext.BaseDirectory, "drug-classes.json"));

    public static ReconReport Sample() => ReconEndpoints.Reconcile(ReconEndpoints.SampleRequest(AsOf), Catalog);

    public static JsonObject Request(string id, string display, string status = "active", decimal dose = 1, decimal frequency = 1, bool prn = false, string route = "Oral") => new()
    {
        ["resourceType"] = "MedicationRequest",
        ["id"] = id,
        ["status"] = status,
        ["medicationCodeableConcept"] = new JsonObject { ["text"] = display },
        ["dosageInstruction"] = new JsonArray(Dosage(dose, frequency, prn, route)),
    };

    public static JsonObject Statement(string id, string display, decimal dose = 1, decimal frequency = 1, bool prn = false, string route = "Oral") => new()
    {
        ["resourceType"] = "MedicationStatement",
        ["id"] = id,
        ["status"] = "active",
        ["medicationCodeableConcept"] = new JsonObject { ["text"] = display },
        ["dosage"] = new JsonArray(Dosage(dose, frequency, prn, route)),
    };

    public static JsonObject Dispense(string id, string display, string handedOver, int daysSupply = 30) => new()
    {
        ["resourceType"] = "MedicationDispense",
        ["id"] = id,
        ["status"] = "completed",
        ["whenHandedOver"] = handedOver,
        ["daysSupply"] = new JsonObject { ["value"] = daysSupply },
        ["medicationCodeableConcept"] = new JsonObject { ["text"] = display },
        ["dosageInstruction"] = new JsonArray(Dosage(1, 1, false, "Oral")),
    };

    private static JsonObject Dosage(decimal dose, decimal frequency, bool prn, string route) => new()
    {
        ["asNeededBoolean"] = prn,
        ["route"] = new JsonObject { ["text"] = route },
        ["timing"] = new JsonObject { ["repeat"] = new JsonObject { ["frequency"] = frequency, ["period"] = 1, ["periodUnit"] = "d" } },
        ["doseAndRate"] = new JsonArray(new JsonObject { ["doseQuantity"] = new JsonObject { ["value"] = dose } }),
    };

    public static JsonObject Bundle(params JsonObject[] resources) => new()
    {
        ["resourceType"] = "Bundle",
        ["type"] = "collection",
        ["entry"] = new JsonArray(resources.Select(r => (JsonNode)new JsonObject { ["resource"] = r }).ToArray()),
    };

    public static ReconReport Run(JsonObject plan, params JsonObject[] history)
    {
        var sources = new List<SourceInput> { new("Plan", SourceRole.Plan, plan) };
        sources.AddRange(history.Select((h, i) => new SourceInput($"History {i + 1}", SourceRole.History, h)));
        return ReconEndpoints.Reconcile(new ReconRequest(sources, AsOf), Catalog);
    }
}
