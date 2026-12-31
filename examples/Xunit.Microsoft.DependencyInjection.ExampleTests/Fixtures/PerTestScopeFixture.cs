namespace Xunit.Microsoft.DependencyInjection.ExampleTests.Fixtures;

/// <summary>Gives each test its own service scope.</summary>
public class PerTestScopeFixture : TestBedFixture
{
    /// <summary>Lets a test look at the services of the tests before it.</summary>
    public List<DisposableScopedService> ServicesOfEarlierTests { get; } = [];

    protected override bool UsePerTestScope => true;

    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddScoped<DisposableScopedService>();
}
