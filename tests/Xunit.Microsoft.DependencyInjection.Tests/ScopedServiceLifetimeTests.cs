using Xunit.Sdk;
using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Tests;

/// <summary>
/// The scope behind <see cref="TestBedFixture.GetScopedService{T}(ITestOutputHelper)"/> belongs to the test
/// that called it. Most of these tests create a fixture by hand and send it the notification xUnit.net
/// sends when a test finishes; <see cref="ScopedServiceLifetimeInATestRunTests{TFixture}"/> covers the
/// notifications of a real run.
/// </summary>
public class ScopedServiceLifetimeTests(ITestOutputHelper testOutputHelper)
{
    private static IXunitTest CurrentTest => (IXunitTest)TestContext.Current.Test!;

    [Fact]
    public async Task DisposeAsync_WhenAScopedServiceFailsToDispose_StillRunsTheDerivedFixturesDispose()
    {
        var fixture = new FailingScopeFixture();
        Assert.NotNull(fixture.GetScopedService<FailsToDispose>(TestContext.Current.TestOutputHelper!));

        await Assert.ThrowsAsync<NotSupportedException>(async () => await fixture.DisposeAsync());

        Assert.True(fixture.DerivedDisposeRan);
    }

    private sealed class FailingScopeFixture : TestBedFixture
    {
        public bool DerivedDisposeRan { get; private set; }

        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services.AddScoped<FailsToDispose>();

        protected override void Dispose(bool disposing)
        {
            DerivedDisposeRan = true;
            base.Dispose(disposing);
        }
    }

    private sealed class FailsToDispose : IDisposable
    {
        public void Dispose() => throw new NotSupportedException();
    }

    [Fact]
    public async Task Service_IsAliveUntilItsTestFinishes()
    {
        await using var fixture = new ScopedFixture();
        var service = fixture.GetScopedService<DisposableService>(testOutputHelper)!;
        Assert.Equal(0, service.DisposeCount);

        await FinishTestAsync(fixture, CurrentTest);

        Assert.Equal(1, service.DisposeCount);
    }

    [Fact]
    public async Task Service_ResolvedWithoutAnOutputHelper_IsAliveUntilItsTestFinishes()
    {
        await using var fixture = new ScopedFixture();
        var service = fixture.GetScopedService<DisposableService>()!;
        Assert.NotSame(service, fixture.GetScopedService<DisposableService>());
        Assert.Equal(0, service.DisposeCount);

        await FinishTestAsync(fixture, CurrentTest);

        Assert.Equal(1, service.DisposeCount);
    }

    [Fact]
    public async Task Service_IsNotDisposedAgainWithTheFixture()
    {
        var fixture = new ScopedFixture();
        var service = fixture.GetScopedService<DisposableService>(testOutputHelper)!;

        await FinishTestAsync(fixture, CurrentTest);
        await fixture.DisposeAsync();

        Assert.Equal(1, service.DisposeCount);
    }

    [Fact]
    public async Task EachCall_HasItsOwnScope()
    {
        await using var fixture = new ScopedFixture();

        Assert.NotSame(
            fixture.GetScopedService<DisposableService>(testOutputHelper),
            fixture.GetScopedService<DisposableService>(testOutputHelper));
    }

    [Fact]
    public async Task WithoutACurrentTest_ServiceLivesUntilTheFixtureIsDisposed()
    {
        var fixture = new ScopedFixture();
        var service = await OutsideAnyTest(() => fixture.GetScopedService<DisposableService>(testOutputHelper)!);

        await FinishTestAsync(fixture, CurrentTest);
        Assert.Equal(0, service.DisposeCount);

        await fixture.DisposeAsync();
        Assert.Equal(1, service.DisposeCount);
    }

    [Fact]
    public async Task ConcurrentTests_DoNotDisposeEachOthersServices()
    {
        await using var fixture = new ScopedFixture();
        var tests = Enumerable.Range(0, 32).Select(i => CreateTest($"concurrent-{i}")).ToArray();
        var allResolved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstHalfFinished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var remaining = tests.Length;

        // Every simulated test holds its services until all of them have resolved theirs. The first half then
        // finishes, concurrently, while the second half is still running.
        async Task RunAsync(IXunitTest test, bool finishesFirst)
        {
            TestContext.SetForTest(test, TestEngineStatus.Running, TestContext.Current.CancellationToken);
            var services = Enumerable.Range(0, 20)
                .Select(_ => fixture.GetScopedService<DisposableService>(testOutputHelper)!)
                .ToArray();
            if (Interlocked.Decrement(ref remaining) == 0)
            {
                allResolved.SetResult();
            }
            await (finishesFirst ? allResolved : firstHalfFinished).Task;

            Assert.All(services, service => Assert.Equal(0, service.DisposeCount));
            await FinishTestAsync(fixture, test);
            Assert.All(services, service => Assert.Equal(1, service.DisposeCount));
        }

        var half = tests.Length / 2;
        var secondHalf = tests[half..].Select(test => Task.Run(() => RunAsync(test, finishesFirst: false))).ToArray();
        await Task.WhenAll(tests[..half].Select(test => Task.Run(() => RunAsync(test, finishesFirst: true))));
        firstHalfFinished.SetResult();
        await Task.WhenAll(secondHalf);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FixtureDisposal_DisposesScopesBeforeTheRootContainer(bool async)
    {
        var fixture = new ScopedFixture();
        var service = fixture.GetScopedService<ServiceUsingASingletonOnDispose>(testOutputHelper)!;

        if (async)
        {
            await fixture.DisposeAsync();
        }
        else
        {
            fixture.Dispose();
        }

        Assert.False(service.SingletonWasDisposedFirst);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AsyncOnlyDisposable_IsDisposedAsynchronously(bool finishTest)
    {
        var fixture = new ScopedFixture();
        var service = fixture.GetScopedService<AsyncOnlyDisposableService>(testOutputHelper)!;

        if (finishTest)
        {
            await FinishTestAsync(fixture, CurrentTest);
            Assert.Equal(1, service.DisposeCount);
        }
        await fixture.DisposeAsync();

        Assert.Equal(1, service.DisposeCount);
    }

    [Fact]
    public async Task FailingDisposal_AtTheEndOfATest_IsReportedAndDoesNotStopTheOthers()
    {
        await using var fixture = new ScopedFixture();
        var before = fixture.GetScopedService<DisposableService>(testOutputHelper)!;
        fixture.GetScopedService<ThrowingOnDisposeService>(testOutputHelper);
        var after = fixture.GetScopedService<DisposableService>(testOutputHelper)!;

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => FinishTestAsync(fixture, CurrentTest).AsTask());

        Assert.Equal(ThrowingOnDisposeService.Message, exception.Message);
        Assert.Equal(1, before.DisposeCount);
        Assert.Equal(1, after.DisposeCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailingDisposals_WithTheFixture_AreAllReportedAndDoNotStopTheOthers(bool async)
    {
        var fixture = new ScopedFixture();
        var singleton = fixture.GetService<DisposableSingleton>()!;
        var before = fixture.GetScopedService<DisposableService>(testOutputHelper)!;
        fixture.GetScopedService<ThrowingOnDisposeService>(testOutputHelper);
        fixture.GetScopedService<ThrowingOnDisposeService>(testOutputHelper);
        var after = fixture.GetScopedService<DisposableService>(testOutputHelper)!;

        var exception = async
            ? await Assert.ThrowsAsync<AggregateException>(() => fixture.DisposeAsync().AsTask())
            : Assert.Throws<AggregateException>(fixture.Dispose);

        Assert.Equal(2, exception.InnerExceptions.Count);
        Assert.Equal(1, before.DisposeCount);
        Assert.Equal(1, after.DisposeCount);
        Assert.True(singleton.IsDisposed);
    }

    [Fact]
    public async Task FailingFixtureCleanup_DoesNotLeakScopesOrTheContainer()
    {
        var fixture = new FailingCleanupFixture();
        var singleton = fixture.GetService<DisposableSingleton>()!;
        var service = fixture.GetScopedService<DisposableService>(testOutputHelper)!;

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.DisposeAsync().AsTask());

        Assert.Equal(FailingCleanupFixture.Message, exception.Message);
        Assert.Equal(1, service.DisposeCount);
        Assert.True(singleton.IsDisposed);
    }

    [Fact]
    public async Task FixtureCleanup_CanStillUseScopedServices()
    {
        var fixture = new CleanupUsingScopedServiceFixture();

        await fixture.DisposeAsync();

        Assert.Equal(0, fixture.DisposeCountDuringCleanup);
        Assert.Equal(1, fixture.Service!.DisposeCount);
    }

    /// <summary>
    /// Implementing the interface again replaces the base class's implementation, so the fixture no longer
    /// hears that a test finished. The user's hook must run, and the scope must not outlive the fixture.
    /// A test class derived from <see cref="TestBed{TFixture}"/> releases it earlier; this one is not.
    /// </summary>
    [Fact]
    public async Task FixtureReplacingTheTestHook_WithoutATestBed_ReleasesScopesWithTheFixture()
    {
        var fixture = new AsyncTestHookFixture();
        var service = fixture.GetScopedService<DisposableService>(testOutputHelper)!;

        await FinishTestAsync(fixture, CurrentTest);
        Assert.Equal([CurrentTest.UniqueID], fixture.FinishedTests);
        Assert.Equal(0, service.DisposeCount);

        await fixture.DisposeAsync();
        Assert.Equal(1, service.DisposeCount);
    }

    private static ValueTask FinishTestAsync(TestBedFixture fixture, IXunitTest test)
        => ((INotifyTestLifecycleAsync)fixture).OnTestFinishedAsync(test);

    private static XunitTest CreateTest(string uniqueId)
        => new(CurrentTest.TestCase, CurrentTest.TestMethod, disableParallelization: false, @explicit: null, skipReason: null,
            skipType: null, skipUnless: null, skipWhen: null, testDisplayName: uniqueId, testLabel: null, uniqueID: uniqueId);

    private static Task<T> OutsideAnyTest<T>(Func<T> action)
    {
        using (ExecutionContext.SuppressFlow())
        {
            return Task.Run(() =>
            {
                Assert.Null(TestContext.Current.Test);
                return action();
            });
        }
    }

    private sealed class FailingCleanupFixture : ScopedFixture
    {
        public const string Message = "Fixture cleanup failed.";

        protected override ValueTask DisposeAsyncCore() => throw new InvalidOperationException(Message);
    }

    private sealed class CleanupUsingScopedServiceFixture : ScopedFixture
    {
        public DisposableService? Service { get; private set; }

        public int? DisposeCountDuringCleanup { get; private set; }

        protected override async ValueTask DisposeAsyncCore()
        {
            Service = GetScopedService<DisposableService>(TestContext.Current.TestOutputHelper!);
            await Task.Yield();
            DisposeCountDuringCleanup = Service!.DisposeCount;
        }
    }
}
