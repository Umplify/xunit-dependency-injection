using Xunit.Microsoft.DependencyInjection.TestsOrder;

namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>
/// Example showing how long a service returned by <c>GetScopedService&lt;T&gt;()</c> lives: it is usable for
/// the whole test, including the test class's own cleanup, and is disposed once that test has finished.
/// </summary>
[TestMethodOrderer(typeof(TestPriorityOrderer))]
public class ScopedServiceLifetimeTests(ITestOutputHelper testOutputHelper, ScopedLifetimeFixture fixture)
    : TestBedWithDI<ScopedLifetimeFixture>(testOutputHelper, fixture)
{
    private DisposableScopedService? _service;

    [Fact, TestOrder(1)]
    public async Task ScopedServiceIsUsableDuringTheTest()
    {
        _service = GetScopedService<DisposableScopedService>()!;
        _fixture.ServiceOfEarlierTest = _service;

        await Task.Yield();

        Assert.False(_service.IsDisposed);
        Assert.Equal("result", _service.Query());
    }

    [Fact, TestOrder(2)]
    public void ScopedServiceIsDisposedOnceItsTestHasFinished()
    {
        Assert.SkipWhen(_fixture.ServiceOfEarlierTest is null, "Run the whole class: this test inspects the service of the first one.");

        Assert.True(_fixture.ServiceOfEarlierTest.IsDisposed);
    }

    [Fact]
    public void EachCallReturnsAServiceFromItsOwnScope()
        => Assert.NotSame(
            GetScopedService<DisposableScopedService>(),
            _fixture.GetScopedService<DisposableScopedService>(_testOutputHelper));

    protected override ValueTask DisposeAsyncCore()
    {
        // The scope outlives the test class instance, so cleanup can still use the service.
        _service?.Query();
        return base.DisposeAsyncCore();
    }
}
