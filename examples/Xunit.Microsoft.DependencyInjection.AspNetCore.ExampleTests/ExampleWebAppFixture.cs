namespace Xunit.Microsoft.DependencyInjection.AspNetCore.ExampleTests;

/// <summary>Runs the example application in memory, with exchange rates that the tests know.</summary>
public class ExampleWebAppFixture : TestBedWebApplicationFixture<Program>
{
    // Runs after the registrations in Program.cs, so what is registered here replaces them.
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton<IExchangeRates, FakeExchangeRates>();
}

public class FakeExchangeRates : IExchangeRates
{
    public decimal Rate { get; set; } = 2;

    public decimal GetRate(string currency) => Rate;
}
