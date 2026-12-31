namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>
/// From 12.0 the scoped services injected into a test belong to that test. The next test gets new ones, and the old ones
/// have been disposed by then.
/// </summary>
/// <remarks>Not run in parallel, only because the first two tests look at each other's service.</remarks>
[TestClass(DisableParallelization = true)]
public class PerTestScopeTests(PerTestScopeFixture fixture) : TestBedWithDI<PerTestScopeFixture>(fixture)
{
    [Inject]
    private DisposableScopedService Service { get; set; } = null!;

    [Fact]
    public void OneTestHasItsOwnService() => AssertServiceIsNewAndEarlierOnesAreDisposed();

    [Fact]
    public void AnotherTestHasItsOwnService() => AssertServiceIsNewAndEarlierOnesAreDisposed();

    [Fact]
    public void AllServicesOfATestComeFromTheSameScope()
    {
        Assert.Same(Service, GetService<DisposableScopedService>());

        // Still asks for a new scope, for example to check with a fresh DbContext what another one has saved.
        Assert.NotSame(Service, GetScopedService<DisposableScopedService>());
    }

    private void AssertServiceIsNewAndEarlierOnesAreDisposed()
    {
        Assert.Equal("result", Service.Query());
        Assert.DoesNotContain(Service, _fixture.ServicesOfEarlierTests);
        Assert.All(_fixture.ServicesOfEarlierTests, service => Assert.True(service.IsDisposed));

        _fixture.ServicesOfEarlierTests.Add(Service);
    }

    protected override ValueTask DisposeAsyncCore()
    {
        // The scope outlives the test class instance, so cleanup can still use the service.
        Service.Query();
        return base.DisposeAsyncCore();
    }
}

/// <summary>
/// With <c>UsePerTestScope => false</c> scoped services come from the root container, so state that one test leaves in
/// them is there for the next one.
/// </summary>
public class SharedScopeTests(SharedScopeFixture fixture) : TestBedWithDI<SharedScopeFixture>(fixture)
{
    [Inject]
    private DisposableScopedService Service { get; set; } = null!;

    [Fact]
    public void OneTestSharesTheService() => AssertServiceIsTheOneOfEarlierTests();

    [Fact]
    public void AnotherTestSharesTheService() => AssertServiceIsTheOneOfEarlierTests();

    private void AssertServiceIsTheOneOfEarlierTests()
    {
        Assert.Equal("result", Service.Query());
        Assert.Same(Service, _fixture.GetService<DisposableScopedService>());
        Assert.All(_fixture.ServicesOfEarlierTests, service => Assert.Same(Service, service));

        _fixture.ServicesOfEarlierTests.Add(Service);
    }
}
