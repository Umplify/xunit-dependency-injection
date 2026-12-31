using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Tests;

/// <summary>Which container or scope each method of the fixture uses.</summary>
public class FixtureMethodsTests
{
    private const string Key = "key";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Methods_UseTheRootContainerOrANewScope(bool usePerTestScope)
    {
        await using var fixture = new Fixture(usePerTestScope);
        var root = fixture.GetServiceProvider();

        Assert.Same(root, fixture.GetServiceProvider());
        Assert.Same(root.GetService<DisposableService>(), fixture.GetService<DisposableService>());
        Assert.Same(root.GetKeyedService<DisposableService>(Key), fixture.GetKeyedService<DisposableService>(Key));

        var service = fixture.GetScopedService<DisposableService>()!;
        await using (var scope = fixture.GetAsyncScope())
        {
            Assert.Equal(
                4,
                new[]
                {
                    root.GetService<DisposableService>(),
                    service,
                    fixture.GetScopedService<DisposableService>(),
                    scope.ServiceProvider.GetService<DisposableService>(),
                }.Distinct().Count());
        }
        Assert.Equal(0, service.DisposeCount);

        await ((INotifyTestLifecycleAsync)fixture).OnTestFinishedAsync((IXunitTest)TestContext.Current.Test!);
        Assert.Equal(1, service.DisposeCount);
    }

    private sealed class Fixture(bool usePerTestScope) : TestBedFixture
    {
        protected override bool UsePerTestScope => usePerTestScope;

        // The root container would otherwise refuse the scoped services.
        protected override ServiceProviderOptions? GetServiceProviderOptions() => new() { ValidateScopes = false };

        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services.AddScoped<DisposableService>().AddKeyedScoped<DisposableService>(Key);
    }
}
