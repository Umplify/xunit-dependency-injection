namespace Xunit.Microsoft.DependencyInjection.ExampleTests.Fixtures;

/// <summary>Gives each test its own service scope, as every fixture does by default from 12.0.</summary>
public class PerTestScopeFixture : TestBedFixture
{
    /// <summary>Lets a test look at the services of the tests before it.</summary>
    public List<DisposableScopedService> ServicesOfEarlierTests { get; } = [];

    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddScoped<DisposableScopedService>();
}

/// <summary>Lets all tests share the scoped services, as in 11.x. This also turns the validation of scopes off.</summary>
public class SharedScopeFixture : PerTestScopeFixture
{
    protected override bool UsePerTestScope => false;
}
