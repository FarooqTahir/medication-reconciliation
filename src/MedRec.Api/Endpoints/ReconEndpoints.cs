using System.Text.Json.Nodes;
using MedRec.Api.Fhir;
using MedRec.Api.Reconciliation;

namespace MedRec.Api.Endpoints;

public sealed record SourceInput(string Label, SourceRole Role, JsonNode? Bundle);

public sealed record ReconRequest(IReadOnlyList<SourceInput> Sources, DateOnly? AsOf);

public static class ReconEndpoints
{
    public static void MapReconEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/report/sample", (DrugCatalog catalog, TimeProvider clock) =>
            Results.Ok(Reconcile(SampleRequest(DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime)), catalog)));

        app.MapPost("/api/reconcile", (ReconRequest request, DrugCatalog catalog, TimeProvider clock) =>
        {
            if (request.Sources is null || request.Sources.Count(s => s.Role == SourceRole.Plan) != 1 || request.Sources.Count < 2)
            {
                return Results.BadRequest(new { error = "Send one source with role Plan and at least one with role History." });
            }

            try
            {
                return Results.Ok(Reconcile(request with { AsOf = request.AsOf ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) }, catalog));
            }
            catch (FormatException e)
            {
                return Results.BadRequest(new { error = e.Message });
            }
        });

        app.MapPost("/api/reconcile/fhir-list", (ReconRequest request, DrugCatalog catalog, TimeProvider clock) =>
        {
            var report = Reconcile(request with { AsOf = request.AsOf ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) }, catalog);
            return Results.Content(FhirList.Build(report).ToJsonString(), "application/fhir+json");
        });
    }

    public static ReconReport Reconcile(ReconRequest request, DrugCatalog catalog)
    {
        var asOf = request.AsOf ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var entries = request.Sources.SelectMany(s => MedicationReader.Read(s.Bundle, s.Label, s.Role, asOf)).ToList();
        var sources = request.Sources.Select(s => new SourceSummary(s.Label, s.Role, entries.Count(e => e.Source == s.Label))).ToList();
        return Reconciler.Run(entries, sources, catalog, asOf);
    }

    public static ReconRequest SampleRequest(DateOnly asOf)
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "wwwroot", "samples");
        if (!Directory.Exists(dir))
        {
            dir = Path.Combine(AppContext.BaseDirectory, "samples");
        }

        JsonNode? Read(string name) => JsonNode.Parse(File.ReadAllText(Path.Combine(dir, name)));
        return new ReconRequest(
        [
            new SourceInput("Discharge orders", SourceRole.Plan, Read("discharge-orders.json")),
            new SourceInput("Pharmacy fills", SourceRole.History, Read("pharmacy-fills.json")),
            new SourceInput("Patient reported", SourceRole.History, Read("patient-reported.json")),
        ], asOf);
    }
}

/// <summary>Writes the result as a FHIR List of medications, one entry per ingredient, flagged when it needs review.</summary>
public static class FhirList
{
    public static JsonObject Build(ReconReport report) => new()
    {
        ["resourceType"] = "List",
        ["status"] = "current",
        ["mode"] = "working",
        ["title"] = "Medication reconciliation",
        ["code"] = new JsonObject
        {
            ["coding"] = new JsonArray(new JsonObject { ["system"] = "http://loinc.org", ["code"] = "10160-0", ["display"] = "History of Medication use Narrative" }),
        },
        ["date"] = report.AsOf.ToString("yyyy-MM-dd"),
        ["entry"] = new JsonArray(report.Rows.Select(row => (JsonNode)new JsonObject
        {
            ["flag"] = new JsonObject { ["text"] = row.Status },
            ["item"] = new JsonObject
            {
                ["reference"] = row.Entries[0].Reference,
                ["display"] = row.Entries[0].Display,
            },
        }).ToArray()),
        ["note"] = new JsonArray(report.Rows.SelectMany(r => r.Issues).Concat(report.CrossIssues)
            .Select(i => (JsonNode)new JsonObject { ["text"] = $"[{i.Severity}] {i.Message} {i.Suggestion}" }).ToArray()),
    };
}
