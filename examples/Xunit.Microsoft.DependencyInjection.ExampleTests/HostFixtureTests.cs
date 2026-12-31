using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>
/// Example showing <c>TestBedHostFixture</c>: the services come from a generic host with its environment, its
/// configuration and its running hosted services.
/// </summary>
public class HostFixtureTests(CatalogHostFixture fixture) : TestBedWithDI<CatalogHostFixture>(fixture)
{
    [Inject(Required = true)]
    private Catalog Catalog { get; set; } = null!;

    [Inject(Required = true)]
    private IOptions<CatalogOptions> Options { get; set; } = null!;

    [Inject(Required = true)]
    private IScopedService ScopedService { get; set; } = null!;

    [Fact]
    public void HostedServiceHasStarted() => Assert.True(Catalog.IsLoaded);

    [Fact]
    public void SettingsOfTheEnvironmentOverrideTheOthers()
    {
        Assert.True(_fixture.GetService<IHostEnvironment>()!.IsDevelopment());
        Assert.Equal("sample data", Options.Value.Source);  // appsettings.Development.json
        Assert.Equal(50, Options.Value.PageSize);           // appsettings.json
    }

    [Fact]
    public void ScopedServiceBelongsToTheTest() => Assert.Same(ScopedService, GetService<IScopedService>());

    [Fact]
    public async Task HostedServiceStopsWithTheFixture()
    {
        // xUnit.net does this for the fixture of the test class.
        var fixture = new CatalogHostFixture();
        await fixture.InitializeAsync();
        var catalog = fixture.GetService<Catalog>()!;
        Assert.True(catalog.IsLoaded);

        await fixture.DisposeAsync();

        Assert.False(catalog.IsLoaded);
    }
}

/// <summary>Example showing how a fixture selects another environment.</summary>
public class HostFixtureEnvironmentTests(ProductionCatalogHostFixture fixture) : TestBedWithDI<ProductionCatalogHostFixture>(fixture)
{
    [Inject(Required = true)]
    private IOptions<CatalogOptions> Options { get; set; } = null!;

    [Fact]
    public void SettingsOfOtherEnvironmentsAreNotLoaded() => Assert.Equal("supplier feed", Options.Value.Source);
}
