using Microsoft.Extensions.Hosting;

namespace Xunit.Microsoft.DependencyInjection.ExampleTests.Fixtures;

/// <summary>Runs the application's services in a generic host, in the Development environment.</summary>
public class CatalogHostFixture : TestBedHostFixture
{
    // The host validates scopes in Development, so [Inject] needs this for scoped services.
    protected override bool UsePerTestScope => true;

    // The same call as in the application's Program.cs.
    protected override void ConfigureHost(IHostApplicationBuilder builder) => builder.AddCatalog();

    // Runs afterwards, so what is registered here replaces what the application registers.
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddScoped<IScopedService, ScopedService>();
}

/// <summary>The same application in another environment.</summary>
public class ProductionCatalogHostFixture : CatalogHostFixture
{
    protected override string EnvironmentName => Environments.Production;
}
