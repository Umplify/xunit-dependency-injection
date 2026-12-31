namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>A base class for fixtures that keep the defaults of 11.x for now, to upgrade to 12.0 first and fix tests later.</summary>
public abstract class OldDefaultsFixture : TestBedFixture
{
    protected override bool UsePerTestScope => false;                     // also turns the validation of scopes off
    protected override bool UseStandardConfigurationPrecedence => false;
}

public class NotMigratedFixture : OldDefaultsFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddScoped<IScopedService, ScopedService>();
}

/// <summary>Example showing that the root container provides scoped services again, and shares them with all tests.</summary>
public class OldDefaultsTests(NotMigratedFixture fixture) : TestBedWithDI<NotMigratedFixture>(fixture)
{
    [Inject]
    private IScopedService Service { get; set; } = null!;

    [Fact]
    public void ScopedServiceComesFromTheRootContainer() => Assert.Same(_fixture.GetService<IScopedService>(), Service);
}
