namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>A singleton that keeps a scoped service, and with it whatever the first scope left in there.</summary>
public class KeepsAScopedService(IScopedService service)
{
    public IScopedService Service { get; } = service;
}

public class ScopeValidationFixture : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services
            .AddScoped<IScopedService, ScopedService>()
            .AddSingleton<KeepsAScopedService>();
}

/// <summary>Turns the validation off, as in 11.x.</summary>
public class NoScopeValidationFixture : ScopeValidationFixture
{
    protected override ServiceProviderOptions? GetServiceProviderOptions() => new() { ValidateScopes = false };
}

/// <summary>
/// From 12.0 the container validates scopes by default. It refuses to resolve a scoped service from the root container, or
/// into a singleton, because the service would then live as long as the fixture. The message says what to do instead.
/// </summary>
public class ScopeValidationTests(ScopeValidationFixture fixture, NoScopeValidationFixture noValidationFixture)
    : TestBedWithDI<ScopeValidationFixture>(fixture), IClassFixture<NoScopeValidationFixture>
{
    [Inject]
    private IScopedService Service { get; set; } = null!;

    [Fact]
    public void ScopedServicesComeFromAScope()
    {
        // The test class uses the scope of the test.
        Assert.Same(Service, GetService<IScopedService>());

        // The methods of the fixture need a scope of their own.
        Assert.NotNull(_fixture.GetScopedService<IScopedService>());
    }

    [Fact]
    public void ByDefault_TheRootContainerRefusesScopedServices()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => _fixture.GetService<IScopedService>());

        Assert.Contains(nameof(IScopedService), exception.Message);
        Assert.Contains("GetScopedService", exception.Message);
    }

    [Fact]
    public void ByDefault_ASingletonCannotUseAScopedService()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => GetService<KeepsAScopedService>());

        Assert.Contains(nameof(KeepsAScopedService), exception.Message);
        Assert.Contains("GetServiceProviderOptions", exception.Message);
    }

    [Fact]
    public void OptOut_TheRootContainerSharesScopedServicesWithEveryone()
    {
        var service = noValidationFixture.GetService<IScopedService>();

        Assert.NotNull(service);
        Assert.Same(service, noValidationFixture.GetService<IScopedService>());
        Assert.Same(service, noValidationFixture.GetService<KeepsAScopedService>()!.Service);
    }
}
