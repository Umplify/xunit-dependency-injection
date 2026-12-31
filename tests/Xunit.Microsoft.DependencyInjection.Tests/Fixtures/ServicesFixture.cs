namespace Xunit.Microsoft.DependencyInjection.Tests.Fixtures;

public interface IGreeter;

public class Greeter : IGreeter;

public class OtherGreeter : IGreeter;

/// <summary>Only ever registered under a key.</summary>
public class KeyedOnlyService;

/// <summary>Never registered.</summary>
public class UnregisteredService;

/// <summary>Registered, but cannot be constructed because its dependency is not.</summary>
public class ServiceWithMissingDependency(UnregisteredService dependency)
{
    public UnregisteredService Dependency { get; } = dependency;
}

public class ServicesFixture : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services
            .AddSingleton<IGreeter, Greeter>()
            .AddKeyedSingleton<IGreeter, Greeter>("first")
            .AddKeyedSingleton<IGreeter, OtherGreeter>("other")
            .AddKeyedSingleton<KeyedOnlyService>("key")
            .AddTransient<ServiceWithMissingDependency>();
}
