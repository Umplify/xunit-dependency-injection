using Xunit.Sdk;

namespace Xunit.Microsoft.DependencyInjection.Tests;

#pragma warning disable xUnit1000 // The classes that InnerTestRun runs must not be found by the real run.

/// <summary>
/// Checks when the scope of <see cref="TestBedFixture.UsePerTestScope"/> is created and released in runs by
/// xUnit.net itself, including tests that fail and fixtures that replace the notification it relies on.
/// </summary>
public class PerTestScopeInATestRunTests
{
    [Theory]
    [InlineData(typeof(RowsWithScope))]
    [InlineData(typeof(RowsWithScopeAndReplacedHook))]
    [InlineData(typeof(LateRowsWithScope))]
    [InlineData(typeof(LateRowsWithScopeAndReplacedHook))]
    public async Task SwitchOn_EachRowHasItsOwnService_ReleasedAfterTheTestClassWasCleanedUp(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        AssertPassed(run, count: 2);
        Assert.Equal(
            [
                "service 1 created", "test uses service 1", "cleanup uses service 1", "service 1 released",
                "service 2 created", "test uses service 2", "cleanup uses service 2", "service 2 released",
                "fixture disposed",
            ],
            run.Events);
    }

    [Theory]
    [InlineData(typeof(RowsWithoutScope))]
    [InlineData(typeof(RowsWithoutScopeAndReplacedHook))]
    public async Task SwitchOff_AllTestsShareTheService_ReleasedWithTheFixture(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        AssertPassed(run, count: 2);
        Assert.Equal(
            [
                "service 1 created",
                "test uses service 1", "cleanup uses service 1",
                "test uses service 1", "cleanup uses service 1",
                "fixture disposed", "service 1 released",
            ],
            run.Events);
    }

    internal abstract class UsesTheService<TFixture>(TFixture fixture) : TestBedWithDI<TFixture>(fixture)
        where TFixture : TestBedFixture
    {
        [Inject(Required = true)] private RecordedService Service { get; set; } = null!;

        protected async Task UseServiceAsync(int row)
        {
            Assert.InRange(row, 1, 2);
            await Task.Yield();
            GetService<RecordedService>()!.Use("test");
        }

        protected override async ValueTask DisposeAsyncCore()
        {
            await Task.Yield();
            Service.Use("cleanup");
        }
    }

    internal abstract class Rows<TFixture>(TFixture fixture) : UsesTheService<TFixture>(fixture)
        where TFixture : TestBedFixture
    {
        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public Task Test(int row) => UseServiceAsync(row);
    }

    internal abstract class LateRows<TFixture>(TFixture fixture) : UsesTheService<TFixture>(fixture)
        where TFixture : TestBedFixture
    {
        // The rows are found while the test case runs, so they share a test case but are still separate tests.
        [Theory(DisableDiscoveryEnumeration = true)]
        [InlineData(1)]
        [InlineData(2)]
        public Task Test(int row) => UseServiceAsync(row);
    }

    internal class RowsWithScope(ScopeOnFixture fixture) : Rows<ScopeOnFixture>(fixture);

    internal class RowsWithScopeAndReplacedHook(ScopeOnHookFixture fixture) : Rows<ScopeOnHookFixture>(fixture);

    internal class RowsWithoutScope(ScopeOffFixture fixture) : Rows<ScopeOffFixture>(fixture);

    internal class RowsWithoutScopeAndReplacedHook(ScopeOffHookFixture fixture) : Rows<ScopeOffHookFixture>(fixture);

    internal class LateRowsWithScope(ScopeOnFixture fixture) : LateRows<ScopeOnFixture>(fixture);

    internal class LateRowsWithScopeAndReplacedHook(ScopeOnHookFixture fixture) : LateRows<ScopeOnHookFixture>(fixture);

    /// <summary>
    /// The fixture's own notification comes after the test class was disposed. The test class steps in only when
    /// a derived fixture has replaced the notification.
    /// </summary>
    [Theory]
    [InlineData(typeof(WithOwnHook), false)]
    [InlineData(typeof(WithStartHookReplaced), false)]
    [InlineData(typeof(WithReplacedHook), true)]
    public async Task GetScopedService_IsReleasedByTheTestClassOnlyIfTheHookIsReplaced(Type testClass, bool byTestClass)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        AssertPassed(run, count: 1);
        string[] end = byTestClass ? ["service 1 released", "test class disposed"] : ["test class disposed", "service 1 released"];
        Assert.Equal(["service 1 created", "test uses service 1", .. end, "fixture disposed"], run.Events);
    }

    internal abstract class ObservedDisposal<TFixture>(TFixture fixture) : TestBed<TFixture>(fixture), IAsyncDisposable
        where TFixture : TestBedFixture
    {
        [Fact]
        public void Test() => _fixture.GetScopedService<RecordedService>(_testOutputHelper)!.Use("test");

        async ValueTask IAsyncDisposable.DisposeAsync()
        {
            await DisposeAsync();
            InnerTestRun.Current.Record("test class disposed");
        }
    }

    internal class WithOwnHook(ScopeOffFixture fixture) : ObservedDisposal<ScopeOffFixture>(fixture);

    internal class WithStartHookReplaced(ScopeOffStartHookFixture fixture) : ObservedDisposal<ScopeOffStartHookFixture>(fixture);

    internal class WithReplacedHook(ScopeOffHookFixture fixture) : ObservedDisposal<ScopeOffHookFixture>(fixture);

    /// <summary>
    /// xUnit.net does not dispose an instance whose constructor or InitializeAsync failed. If the fixture's
    /// notification is replaced as well, nothing says that the test finished, but its test case also does.
    /// </summary>
    [Theory]
    [InlineData(typeof(ConstructorThrows), true)]
    [InlineData(typeof(ConstructorThrowsAndHookIsReplaced), true)]
    [InlineData(typeof(ConstructorThrowsAndBothHooksAreReplaced), false)]
    [InlineData(typeof(InitializeThrows), true)]
    [InlineData(typeof(InitializeThrowsAndHookIsReplaced), true)]
    public async Task SetupFails_ScopeIsReleasedWithTheTestUnlessAllHooksAreReplaced(Type testClass, bool withTheTest)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        Assert.Equal(["Setup failed."], run.FailureMessages);
        string[] end = withTheTest ? ["service 1 released", "fixture disposed"] : ["fixture disposed", "service 1 released"];
        Assert.Equal(["service 1 created", .. end], run.Events);
    }

    internal abstract class ConstructorThrows<TFixture> : TestBedWithDI<TFixture>
        where TFixture : TestBedFixture
    {
        protected ConstructorThrows(TFixture fixture) : base(fixture) => throw new InvalidOperationException("Setup failed.");

        [Inject(Required = true)] private RecordedService Service { get; set; } = null!;

        [Fact]
        public void Test() => Service.Use("test");
    }

    internal class ConstructorThrows(ScopeOnFixture fixture) : ConstructorThrows<ScopeOnFixture>(fixture);

    internal class ConstructorThrowsAndHookIsReplaced(ScopeOnHookFixture fixture) : ConstructorThrows<ScopeOnHookFixture>(fixture);

    internal class ConstructorThrowsAndBothHooksAreReplaced(ScopeOnBothHooksFixture fixture)
        : ConstructorThrows<ScopeOnBothHooksFixture>(fixture);

    internal abstract class InitializeThrows<TFixture>(TFixture fixture) : TestBedWithDI<TFixture>(fixture), IAsyncLifetime
        where TFixture : TestBedFixture
    {
        [Inject(Required = true)] private RecordedService Service { get; set; } = null!;

        public ValueTask InitializeAsync() => throw new InvalidOperationException("Setup failed.");

        [Fact]
        public void Test() => Service.Use("test");
    }

    internal class InitializeThrows(ScopeOnFixture fixture) : InitializeThrows<ScopeOnFixture>(fixture);

    internal class InitializeThrowsAndHookIsReplaced(ScopeOnHookFixture fixture) : InitializeThrows<ScopeOnHookFixture>(fixture);

    [Theory]
    [InlineData(typeof(ServiceFailsToDispose))]
    [InlineData(typeof(ServiceFailsToDisposeAndHookIsReplaced))]
    public async Task ServiceFailsToDispose_TestFailsAndItsOtherScopesAreReleased(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        Assert.Equal([ThrowingOnDisposeService.Message], run.FailureMessages);
        AssertReleasedBeforeTheFixture(run, "service 1");
    }

    [Theory]
    [InlineData(typeof(TestAndDisposalFail))]
    [InlineData(typeof(TestAndDisposalFailAndHookIsReplaced))]
    public async Task TestAndDisposalFail_BothAreReported(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        Assert.Contains("Test failed.", run.FailureMessages);
        Assert.Contains(ThrowingOnDisposeService.Message, run.FailureMessages);
        AssertReleasedBeforeTheFixture(run, "service 1");
    }

    internal abstract class DisposalFails<TFixture>(TFixture fixture, bool testFails) : TestBedWithDI<TFixture>(fixture)
        where TFixture : TestBedFixture
    {
        [Inject(Required = true)] private ThrowingOnDisposeService Failing { get; set; } = null!;

        [Fact]
        public void Test()
        {
            // The failing service is in the test's shared scope. This one has a scope of its own, because a failure
            // makes version 10 of Microsoft's container skip the rest of the same scope. Version 11 does not.
            GetScopedService<RecordedService>()!.Use("test");
            Assert.NotNull(Failing);
            if (testFails)
            {
                Assert.Fail("Test failed.");
            }
        }
    }

    internal class ServiceFailsToDispose(ScopeOnFixture fixture)
        : DisposalFails<ScopeOnFixture>(fixture, testFails: false);

    internal class ServiceFailsToDisposeAndHookIsReplaced(ScopeOnHookFixture fixture)
        : DisposalFails<ScopeOnHookFixture>(fixture, testFails: false);

    internal class TestAndDisposalFail(ScopeOnFixture fixture)
        : DisposalFails<ScopeOnFixture>(fixture, testFails: true);

    internal class TestAndDisposalFailAndHookIsReplaced(ScopeOnHookFixture fixture)
        : DisposalFails<ScopeOnHookFixture>(fixture, testFails: true);

    [Fact]
    public async Task TestTimesOut_ScopeIsReleased()
    {
        var run = await InnerTestRun.RunAsync(typeof(TimesOut));

        Assert.IsType<ITestFailed>(Assert.Single(run.Results), exactMatch: false);
        AssertReleasedBeforeTheFixture(run, "service 1");
    }

    internal class TimesOut(ScopeOnFixture fixture) : TestBedWithDI<ScopeOnFixture>(fixture)
    {
        [Inject(Required = true)] private RecordedService Service { get; set; } = null!;

#pragma warning disable xUnit1069 // Ending the test after its timeout, while the run goes on, can add errors to the run.
        // Long enough for the container to be built first, also on a busy machine.
        [Fact(Timeout = 1000)]
        public async Task Test()
        {
            Service.Use("test");
            await new TaskCompletionSource().Task;
        }
#pragma warning restore xUnit1069
    }

    [Theory]
    [InlineData(typeof(ParallelRowsWithScope))]
    [InlineData(typeof(ParallelRowsWithScopeAndReplacedHook))]
    public async Task ParallelTests_NeverShareAServiceOrLoseTheirOwn(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass, ParallelMode.All);

        AssertPassed(run, count: 2 * ParallelRows.Count);
        // Two events for each test, and nothing left for the fixture to release.
        Assert.Equal(4 * ParallelRows.Count + 1, run.Events.Length);
        Assert.Equal("fixture disposed", run.Events[^1]);
        Assert.True(MostAliveAtOnce(run.Events) > 1, "The tests did not run in parallel.");
    }

    internal static class ParallelRows
    {
        public const int Count = 500;

        public static IEnumerable<TheoryDataRow<int>> All => Enumerable.Range(0, Count).Select(row => new TheoryDataRow<int>(row));
    }

    internal abstract class ParallelRows<TFixture>(TFixture fixture) : TestBedWithDI<TFixture>(fixture)
        where TFixture : TestBedFixture
    {
        [Inject(Required = true)] private RecordedService Service { get; set; } = null!;

        [Theory]
        [MemberData(nameof(ParallelRows.All), MemberType = typeof(ParallelRows))]
        public Task Test(int row) => HoldServiceAsync(row);

        [Theory]
        [MemberData(nameof(ParallelRows.All), MemberType = typeof(ParallelRows), DisableDiscoveryEnumeration = true)]
        public Task LateTest(int row) => HoldServiceAsync(row);

        private async Task HoldServiceAsync(int row)
        {
            Assert.True(Service.TryClaim(), "Another test has the same service.");
            await Task.Delay(1 + (row % 4), TestContext.Current.CancellationToken);
            Assert.Same(Service, GetService<RecordedService>());
            Assert.False(Service.IsDisposed);
        }

        protected override async ValueTask DisposeAsyncCore()
        {
            await Task.Yield();
            Assert.False(Service.IsDisposed);
        }
    }

    internal class ParallelRowsWithScope(ScopeOnFixture fixture) : ParallelRows<ScopeOnFixture>(fixture);

    internal class ParallelRowsWithScopeAndReplacedHook(ScopeOnHookFixture fixture) : ParallelRows<ScopeOnHookFixture>(fixture);

    /// <summary>Identical rows are separate tests, but xUnit.net gives them the same unique ID.</summary>
    [Theory]
    [InlineData(typeof(IdenticalRowsWithScope))]
    [InlineData(typeof(IdenticalRowsWithScopeAndReplacedHook))]
    [InlineData(typeof(IdenticalRowsUsingGetScopedService))]
    public async Task ParallelTestsWithTheSameId_DoNotReleaseEachOthersServices(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass, ParallelMode.All);

        AssertPassed(run, count: 2);
        Assert.Single(run.Results.Select(result => result.TestUniqueID).Distinct());
        Assert.Equal("fixture disposed", run.Events[^1]);
    }

    internal abstract class IdenticalRows<TFixture>(TFixture fixture) : TestBedWithDI<TFixture>(fixture)
        where TFixture : RecordingFixture
    {
        protected virtual RecordedService Resolve() => GetService<RecordedService>()!;

#pragma warning disable xUnit1025 // The duplicate is the point.
        [Theory]
        [InlineData(1)]
        [InlineData(1)]
#pragma warning restore xUnit1025
        public async Task Test(int row)
        {
            Assert.Equal(1, row);
            var service = Resolve();

            // One test ends as soon as both have their service. The other goes on until that one's was released.
            var isSecond = await _fixture.BothTestsAreRunning.SignalAndWaitAsync();
            Assert.True(service.TryClaim(), "The other test has the same service.");
            if (isSecond)
            {
                Assert.True(SpinWait.SpinUntil(AnyServiceWasReleased, TimeSpan.FromSeconds(10)));
                Assert.False(service.IsDisposed);
            }
        }
    }

    private static bool AnyServiceWasReleased() => InnerTestRun.Current.Events.Any(entry => entry.EndsWith("released"));

    internal class IdenticalRowsWithScope(ScopeOnFixture fixture) : IdenticalRows<ScopeOnFixture>(fixture);

    internal class IdenticalRowsWithScopeAndReplacedHook(ScopeOnHookFixture fixture) : IdenticalRows<ScopeOnHookFixture>(fixture);

    internal class IdenticalRowsUsingGetScopedService(ScopeOffFixture fixture) : IdenticalRows<ScopeOffFixture>(fixture)
    {
        protected override RecordedService Resolve() => GetScopedService<RecordedService>()!;
    }

    private static void AssertPassed(InnerTestRun run, int count)
    {
        Assert.All(run.Results, result => Assert.IsType<ITestPassed>(result, exactMatch: false));
        Assert.Equal(count, run.Results.Length);
    }

    private static void AssertReleasedBeforeTheFixture(InnerTestRun run, string service)
        => Assert.Contains($"{service} released", run.Events.TakeWhile(entry => entry != "fixture disposed"));

    private static int MostAliveAtOnce(IEnumerable<string> events)
    {
        var alive = 0;
        return events.Max(entry => alive += entry.EndsWith("created") ? 1 : entry.EndsWith("released") ? -1 : 0);
    }
}
