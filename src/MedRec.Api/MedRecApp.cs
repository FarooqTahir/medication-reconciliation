using System.Text.Json.Serialization;
using MedRec.Api.Endpoints;
using MedRec.Api.Reconciliation;

namespace MedRec.Api;

public static class MedRecApp
{
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        configure?.Invoke(builder);

        var catalogPath = builder.Configuration["Catalog:Path"] ?? Path.Combine(AppContext.BaseDirectory, "drug-classes.json");
        builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(_ => DrugCatalog.Load(catalogPath));

        var app = builder.Build();
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapReconEndpoints();
        return app;
    }
}
