using Xunit.Sdk;

namespace Xunit.Microsoft.DependencyInjection.Tests;

#pragma warning disable xUnit1000 // The classes that InnerTestRun runs must not be found by the real run.

/// <summary>
/// xUnit.net calls only <c>DisposeAsync</c> on a class that is also <see cref="IDisposable"/>, so these check in runs
/// by xUnit.net itself that the synchronous cleanup of <see cref="TestBed{TFixture}"/> is not left out.
/// </summary>
public class TestBedCleanupTests
{
    [Theory]
    [InlineData(typeof(CleansUp))]
    [InlineData(typeof(CleansUpWithReplacedHook))]
    public async Task EveryStepRunsOncePerTest_BeforeTheServicesAreReleased(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        Assert.All(run.Results, result => Assert.IsType<ITestPassed>(result, exactMatch: false));
        Assert.Equal(
            [
                "service 1 created", "async cleanup", "dispose", "clear uses service 1", "service 1 released",
                "service 2 created", "async cleanup", "dispose", "clear uses service 2", "service 2 released",
                "fixture disposed",
            ],
            run.Events);
    }

    [Fact]
    public async Task AFailingStep_IsReported_AndDoesNotSkipTheOthers()
    {
        var run = await InnerTestRun.RunAsync(typeof(FailsToCleanUp));

        Assert.Contains("async cleanup failed", run.FailureMessages);
        Assert.Contains("clear failed", run.FailureMessages);
        Assert.Equal(["service 1 created", "service 1 released", "fixture disposed"], run.Events);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DisposingInBothWays_ClearsOnce(bool asyncFirst)
    {
        await using var fixture = new EmptyFixture();
        var testBed = new CountsClears(fixture);

        if (asyncFirst)
        {
            await testBed.DisposeAsync();
        }
        testBed.Dispose();
        await testBed.DisposeAsync();

        Assert.Equal(1, testBed.Clears);
    }

    internal abstract class CleansUpBase<TFixture>(TFixture fixture) : TestBedWithDI<TFixture>(fixture)
        where TFixture : TestBedFixture
    {
        [Inject(Required = true)] private RecordedService Service { get; set; } = null!;

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public void Row(int row) => Assert.InRange(row, 1, 2);

        protected override ValueTask DisposeAsyncCore()
        {
            InnerTestRun.Current.Record("async cleanup");
            return base.DisposeAsyncCore();
        }

        protected override void Dispose(bool disposing)
        {
            Assert.True(disposing);
            InnerTestRun.Current.Record("dispose");
            base.Dispose(disposing);
        }

        protected override void Clear() => Service.Use("clear");
    }

    internal class CleansUp(ScopeOnFixture fixture) : CleansUpBase<ScopeOnFixture>(fixture);

    internal class CleansUpWithReplacedHook(ScopeOnHookFixture fixture) : CleansUpBase<ScopeOnHookFixture>(fixture);

    internal class FailsToCleanUp(ScopeOnFixture fixture) : TestBedWithDI<ScopeOnFixture>(fixture)
    {
        [Inject(Required = true)] private RecordedService Service { get; set; } = null!;

        [Fact]
        public void Test() => Assert.False(Service.IsDisposed);

        protected override ValueTask DisposeAsyncCore() => throw new InvalidOperationException("async cleanup failed");

        protected override void Clear() => throw new InvalidOperationException("clear failed");
    }

    private sealed class CountsClears(EmptyFixture fixture) : TestBed<EmptyFixture>(fixture)
    {
        public int Clears { get; private set; }

        protected override void Clear() => Clears++;
    }

    private sealed class EmptyFixture : TestBedFixture
    {
        protected override void AddServices(IServiceCollection services, IConfiguration configuration) { }
    }
}
