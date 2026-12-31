namespace Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests.Fixtures;

/// <summary>Registered by every <see cref="SupplierFixture"/>, to tell which fixture a service came from.</summary>
public sealed record Supplier(Type Fixture);

public interface IGreeter;

public class Greeter : IGreeter;

public class FirstGreeter : IGreeter;

public class SecondGreeter : IGreeter;

/// <summary>Never registered.</summary>
public interface IUnregistered;

/// <summary>Registered, but cannot be created because its dependency is not registered.</summary>
public class ServiceWithMissingDependency(IUnregistered dependency)
{
    public IUnregistered Dependency { get; } = dependency;
}

/// <summary>Registered with a factory that returns <see langword="null"/>.</summary>
public interface IAlwaysNull;

/// <summary>Registered by <see cref="AssemblyLevelFixture"/> only.</summary>
public class OnlyInTheAssemblyFixture;

public abstract class SupplierFixture : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services
            .AddSingleton(new Supplier(GetType()))
            .AddSingleton<IGreeter, Greeter>()
            .AddKeyedSingleton<IGreeter, FirstGreeter>("first")
            .AddKeyedSingleton<IGreeter, SecondGreeter>(2)
            .AddScoped<RecordedService>()
            .AddTransient<ServiceWithMissingDependency>()
            .AddTransient<IAlwaysNull>(_ => null!);
}

public class AssemblyLevelFixture : SupplierFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        base.AddServices(services, configuration);
        services.AddSingleton<OnlyInTheAssemblyFixture>();
    }
}

public class ClassLevelFixture : SupplierFixture;

public class DerivedClassLevelFixture : ClassLevelFixture;

public class OtherClassLevelFixture : SupplierFixture;

public class CollectionLevelFixture : SupplierFixture;

public class OtherCollectionLevelFixture : SupplierFixture;

/// <summary>A class fixture that a collection definition declares.</summary>
public class ClassFixtureOfTheCollection : SupplierFixture;

/// <summary>For a collection fixture whose type argument is chosen by the test class.</summary>
public class GenericFixture<T> : SupplierFixture;

/// <summary>Never declared as a fixture.</summary>
public class UndeclaredFixture : SupplierFixture;

/// <summary>A fixture that has nothing to do with this library.</summary>
public class PlainFixture;

[CollectionDefinition(Name)]
public class CollectionWithAFixture : ICollectionFixture<CollectionLevelFixture>
{
    public const string Name = "Collection fixture";
}

[CollectionDefinition(Name)]
public class CollectionWithBothKinds : ICollectionFixture<CollectionLevelFixture>, IClassFixture<ClassFixtureOfTheCollection>
{
    public const string Name = "Collection fixture and class fixture";
}

[CollectionDefinition(Name)]
public class CollectionWithTwoFixtures : ICollectionFixture<CollectionLevelFixture>, ICollectionFixture<OtherCollectionLevelFixture>
{
    public const string Name = "Two collection fixtures";
}

[CollectionDefinition(Name)]
public class CollectionWithAGenericFixture<T> : ICollectionFixture<GenericFixture<T>>
{
    public const string Name = "Generic collection fixture";
}

public class GenericFixtureThatNeedsAService<T>(IGreeter service)
{
    public IGreeter Service { get; } = service;
}

[CollectionDefinition(Name)]
public class CollectionWithAGenericFixtureThatNeedsAService<T> : ICollectionFixture<GenericFixtureThatNeedsAService<T>>
{
    public const string Name = "Generic collection fixture that needs a service";
}
