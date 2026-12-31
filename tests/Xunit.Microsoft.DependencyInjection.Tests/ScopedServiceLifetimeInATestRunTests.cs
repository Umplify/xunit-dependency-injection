using Xunit.Microsoft.DependencyInjection.TestsOrder;

namespace Xunit.Microsoft.DependencyInjection.Tests;

/// <summary>
/// Checks the lifetime of scoped services against the notifications xUnit.net really sends, for a plain
/// fixture and for fixtures that hook the test lifecycle themselves.
/// </summary>
[TestMethodOrderer(typeof(TestPriorityOrderer))]
public abstract class ScopedServiceLifetimeInATestRunTests<TFixture> : TestBed<TFixture>
    where TFixture : ScopedFixture
{
    private readonly DisposableService _resolvedInConstructor;

    protected ScopedServiceLifetimeInATestRunTests(ITestOutputHelper testOutputHelper, TFixture fixture)
        : base(testOutputHelper, fixture)
        => _resolvedInConstructor = Resolve();

    /// <summary>Whether scopes are released when their test finishes, rather than with the fixture.</summary>
    protected virtual bool ReleasedWithTheTest => true;

    [Fact, TestOrder(1)]
    public async Task A_ServicesAreAliveInTheTest()
    {
        var resolvedInTest = Resolve();
        await Task.Yield();

        Assert.Equal(0, resolvedInTest.DisposeCount);
        Assert.Equal(0, _resolvedInConstructor.DisposeCount);
    }

    [Fact, TestOrder(2)]
    public void B_ServicesOfTheFinishedTestAreReleased()
    {
        var servicesOfEarlierTest = _fixture.Resolved.Except([_resolvedInConstructor]).ToArray();
        Assert.SkipWhen(servicesOfEarlierTest.Length == 0, "Inspects the services of the first test, which was not run.");

        // Constructor, test method and DisposeAsync each resolved one.
        Assert.Equal(3, servicesOfEarlierTest.Length);
        Assert.All(servicesOfEarlierTest, service => Assert.Equal(ReleasedWithTheTest ? 1 : 0, service.DisposeCount));
        Assert.Equal(0, _resolvedInConstructor.DisposeCount);
        AssertHooksRan();
    }

    /// <summary>Fails the test if xUnit.net reports it finished before disposing the test class.</summary>
    protected override async ValueTask DisposeAsyncCore()
    {
        var resolvedInCleanup = Resolve();
        await Task.Yield();

        Assert.Equal(0, _resolvedInConstructor.DisposeCount);
        Assert.Equal(0, resolvedInCleanup.DisposeCount);
    }

    protected virtual void AssertHooksRan() { }

    private DisposableService Resolve()
    {
        var service = _fixture.GetScopedService<DisposableService>(_testOutputHelper)!;
        _fixture.Resolved.Add(service);
        return service;
    }
}

public class PlainFixtureRunTests(ITestOutputHelper testOutputHelper, ScopedFixture fixture)
    : ScopedServiceLifetimeInATestRunTests<ScopedFixture>(testOutputHelper, fixture);

public class ClassHookFixtureRunTests(ITestOutputHelper testOutputHelper, ClassHookFixture fixture)
    : ScopedServiceLifetimeInATestRunTests<ClassHookFixture>(testOutputHelper, fixture)
{
    protected override void AssertHooksRan() => Assert.Equal([nameof(ClassHookFixtureRunTests)], _fixture.StartedClasses);
}

public class SyncTestHookFixtureRunTests(ITestOutputHelper testOutputHelper, SyncTestHookFixture fixture)
    : ScopedServiceLifetimeInATestRunTests<SyncTestHookFixture>(testOutputHelper, fixture)
{
    protected override void AssertHooksRan() => Assert.Single(_fixture.FinishedTests);
}

public class AsyncTestHookFixtureRunTests(ITestOutputHelper testOutputHelper, AsyncTestHookFixture fixture)
    : ScopedServiceLifetimeInATestRunTests<AsyncTestHookFixture>(testOutputHelper, fixture)
{
    protected override bool ReleasedWithTheTest => false;

    protected override void AssertHooksRan() => Assert.Single(_fixture.FinishedTests);
}
