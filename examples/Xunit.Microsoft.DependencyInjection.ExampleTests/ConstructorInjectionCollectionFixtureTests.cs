namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>Declares the fixture that all classes of the collection share.</summary>
[CollectionDefinition(Name)]
public class ConstructorInjectionCollection : ICollectionFixture<TestProjectFixture>
{
    public const string Name = "Constructor injection";
}

/// <summary>
/// Example showing constructor injection from a collection fixture, which takes the place of the assembly fixture.
/// The classes of the collection share its singletons.
/// </summary>
[Collection(ConstructorInjectionCollection.Name)]
public class ConstructorInjectionCollectionFixtureTests(ISingletonService singleton, IScopedService scoped, TestProjectFixture fixture)
{
    [Fact]
    public void SingletonIsSharedByTheCollection()
        => Assert.Same(fixture.GetService<ISingletonService>(), singleton);

    [Fact]
    public void ScopedServiceIsNotShared()
        => Assert.NotSame(fixture.GetScopedService<IScopedService>(), scoped);
}
