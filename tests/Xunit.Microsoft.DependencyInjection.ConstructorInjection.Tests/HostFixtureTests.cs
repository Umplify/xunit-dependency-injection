using Microsoft.Extensions.Hosting;

namespace Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests;

/// <summary>
/// A <see cref="TestBedHostFixture"/> supplies constructor parameters as any other fixture does. The container of the
/// host does not let scoped services come from its root, so this also shows that they come from a scope.
/// </summary>
public class HostFixtureTests(IHostEnvironment environment, DisposableService service, [FromKeyedServices("key")] DisposableSingleton keyed)
    : IClassFixture<HostFixtureTests.Fixture>
{
    [Fact]
    public void ServicesOfTheHostAreInjected()
    {
        Assert.Equal("Development", environment.EnvironmentName);
        Assert.Equal(0, service.DisposeCount);
        Assert.NotNull(keyed);
    }

    public class Fixture : TestBedHostFixture
    {
        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services.AddScoped<DisposableService>().AddKeyedScoped<DisposableSingleton>("key");
    }
}
