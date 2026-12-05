using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedRec.Api;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MedRec.Tests;

public class ApiTests
{
    private static async Task<(WebApplication App, HttpClient Client)> StartAsync()
    {
        var app = MedRecApp.Build([], b =>
        {
            b.WebHost.UseUrls("http://127.0.0.1:0");
            b.Logging.ClearProviders();
        });
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return (app, new HttpClient { BaseAddress = new Uri(address) });
    }

    private static object Body(object plan, object history) => new
    {
        asOf = "2026-12-05",
        sources = new object[]
        {
            new { label = "Admission orders", role = "Plan", bundle = plan },
            new { label = "Patient reported", role = "History", bundle = history },
        },
    };

    [Fact]
    public async Task Reconciles_posted_bundles()
    {
        var (app, client) = await StartAsync();
        await using var _ = app;

        var response = await client.PostAsJsonAsync("/api/reconcile", Body(
            Support.Bundle(Support.Request("r1", "Lisinopril 10 MG Oral Tablet")),
            Support.Bundle(Support.Statement("s1", "lisinopril 20 mg tablet"))));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var report = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("DoseChanged", report["rows"]![0]!["issues"]![0]!["kind"]!.GetValue<string>());
    }

    [Fact]
    public async Task Rejects_a_request_without_exactly_one_plan()
    {
        var (app, client) = await StartAsync();
        await using var _ = app;

        var response = await client.PostAsJsonAsync("/api/reconcile", new { sources = new object[] { new { label = "Only", role = "History", bundle = Support.Bundle() } } });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Rejects_a_source_that_is_not_a_bundle()
    {
        var (app, client) = await StartAsync();
        await using var _ = app;

        var response = await client.PostAsJsonAsync("/api/reconcile", Body(new { resourceType = "Patient" }, Support.Bundle()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("not a FHIR Bundle", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Returns_a_fhir_list_with_one_entry_per_medication()
    {
        var (app, client) = await StartAsync();
        await using var _ = app;

        var response = await client.PostAsJsonAsync("/api/reconcile/fhir-list", Body(
            Support.Bundle(Support.Request("r1", "Lisinopril 10 MG Oral Tablet"), Support.Request("r2", "Atorvastatin 40 MG Oral Tablet")),
            Support.Bundle(Support.Statement("s1", "lisinopril 10 mg tablet"))));

        var list = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("List", list["resourceType"]!.GetValue<string>());
        Assert.Equal(2, list["entry"]!.AsArray().Count);
    }

    [Fact]
    public async Task Sample_endpoint_returns_the_three_sources()
    {
        var (app, client) = await StartAsync();
        await using var _ = app;

        var report = JsonNode.Parse(await client.GetStringAsync("/api/report/sample"))!;

        Assert.Equal(3, report["sources"]!.AsArray().Count);
    }
}
