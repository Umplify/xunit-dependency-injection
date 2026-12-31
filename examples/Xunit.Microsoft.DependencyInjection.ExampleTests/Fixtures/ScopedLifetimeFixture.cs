namespace Xunit.Microsoft.DependencyInjection.ExampleTests.Fixtures;

public class ScopedLifetimeFixture : TestBedFixture
{
    /// <summary>Lets one test look at the service an earlier test resolved.</summary>
    public DisposableScopedService? ServiceOfEarlierTest { get; set; }

    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddScoped<DisposableScopedService>();
}
