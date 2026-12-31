namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>
/// Example showing constructor injection from a class fixture, which takes the place of the assembly fixture. Scoped
/// services belong to one test, here to one row of the theory.
/// </summary>
/// <remarks>Not run in parallel, only because the rows look at each other's service.</remarks>
[TestClass(DisableParallelization = true)]
public class ConstructorInjectionClassFixtureTests(ScopedLifetimeFixture fixture, DisposableScopedService service)
    : IClassFixture<ScopedLifetimeFixture>, IDisposable
{
    [Theory]
    [InlineData("one test")]
    [InlineData("another test")]
    public void EachTestHasItsOwnService(string test)
    {
        Assert.False(service.IsDisposed, $"The service of {test} is disposed.");

        // The service of the test before was disposed when that test finished.
        Assert.NotSame(fixture.ServiceOfEarlierTest, service);
        Assert.True(fixture.ServiceOfEarlierTest is null or { IsDisposed: true });
        fixture.ServiceOfEarlierTest = service;
    }

    // The scope outlives the test class instance, so cleanup can still use the service.
    public void Dispose() => service.Query();
}

/// <summary>
/// Example showing that constructor injection also works in a test class that derives from <c>TestBedWithDI</c>.
/// Everything it resolves then comes from the same scope.
/// </summary>
public class ConstructorInjectionTestBedTests(TestProjectFixture fixture, IScopedService service)
    : TestBedWithDI<TestProjectFixture>(fixture)
{
    [Inject(Required = true)]
    private IScopedService Property { get; set; } = null!;

    [Fact]
    public void AllServicesOfATestComeFromTheSameScope()
    {
        Assert.Same(service, Property);
        Assert.Same(service, GetService<IScopedService>());
    }
}
