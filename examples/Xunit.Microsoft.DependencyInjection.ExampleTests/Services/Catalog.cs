using Microsoft.Extensions.Hosting;

namespace Xunit.Microsoft.DependencyInjection.ExampleTests.Services;

public record CatalogOptions
{
    public string? Source { get; set; }
    public int PageSize { get; set; }
}

public class Catalog
{
    public bool IsLoaded { get; set; }
}

/// <summary>Loads the catalog when the application starts, and unloads it when the application stops.</summary>
public class CatalogLoader(Catalog catalog) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        catalog.IsLoaded = true;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        catalog.IsLoaded = false;
        return Task.CompletedTask;
    }
}

/// <summary>What an application calls in its Program.cs, on the builder from <c>Host.CreateApplicationBuilder</c>.</summary>
public static class CatalogHostExtensions
{
    public static IHostApplicationBuilder AddCatalog(this IHostApplicationBuilder builder)
    {
        builder.Services
            .Configure<CatalogOptions>(builder.Configuration.GetSection("Catalog"))
            .AddSingleton<Catalog>()
            .AddHostedService<CatalogLoader>();
        return builder;
    }
}
