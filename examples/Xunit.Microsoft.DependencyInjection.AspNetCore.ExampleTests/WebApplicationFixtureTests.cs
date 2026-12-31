using System.Net.Http.Json;

namespace Xunit.Microsoft.DependencyInjection.AspNetCore.ExampleTests;

/// <summary>
/// Example showing <c>TestBedWebApplicationFixture</c>: tests send requests to the application, and the injected
/// services are the ones that its endpoints use.
/// </summary>
public class WebApplicationFixtureTests(ExampleWebAppFixture fixture) : TestBedWithDI<ExampleWebAppFixture>(fixture)
{
    [Inject(Required = true)]
    private IExchangeRates Rates { get; set; } = null!;

    [Inject(Required = true)]
    private PriceCalculator Calculator { get; set; } = null!;

    [Fact]
    public async Task EndpointUsesTheFake()
    {
        ((FakeExchangeRates)Rates).Rate = 3;

        // 10 * 3, and the fee in appsettings.Development.json of the application.
        Assert.Equal(31, await GetPriceAsync("/prices/EUR?amount=10"));
    }

    [Fact]
    public async Task LogsOfARequestAreInTheOutputOfTheTest()
    {
        await GetPriceAsync("/prices/CHF?amount=20");

        Assert.Contains("Converting 20 to CHF with a fee of 1", _testOutputHelper.Output);
    }

    [Fact]
    public void ScopedServiceOfTheApplicationBelongsToTheTest() => Assert.Same(Calculator, GetService<PriceCalculator>());

    private Task<decimal> GetPriceAsync(string path)
        => _fixture.CreateClient().GetFromJsonAsync<decimal>(path, TestContext.Current.CancellationToken);
}
