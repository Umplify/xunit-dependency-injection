namespace Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests;

#pragma warning disable xUnit1000 // The classes that InnerTestRun runs must not be found by the real run.

/// <summary>
/// Checks when the services injected into a constructor are created and released, including for tests that fail and
/// fixtures that replace the notification <see cref="TestBedFixture"/> relies on.
/// </summary>
public class ScopeLifetimeTests
{
    [Theory]
    [InlineData(typeof(Rows))]
    [InlineData(typeof(RowsWithReplacedHook))]
    [InlineData(typeof(RowsWithPerTestScope))]
    [InlineData(typeof(RowsOfATestBed))]
    [InlineData(typeof(RowsOfATestBedWithReplacedHook))]
    [InlineData(typeof(LateRows))]
    [InlineData(typeof(LateRowsWithReplacedHook))]
    public async Task EachRowHasItsOwnService_ReleasedAfterTheTestClassWasDisposed(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        run.AssertPassed(count: 2);
        Assert.Equal(
            [
                "service 1 created", "test uses service 1", "cleanup uses service 1", "service 1 released",
                "service 2 created", "test uses service 2", "cleanup uses service 2", "service 2 released",
                "fixture disposed",
            ],
            run.Events);
    }

    internal abstract class RowsBase(RecordedService service) : IAsyncDisposable
    {
        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public Task Test(int row) => UseServiceAsync(service, row);

        public ValueTask DisposeAsync() => UseServiceForCleanupAsync(service);
    }

    internal class Rows(RecordedService service) : RowsBase(service), IClassFixture<ScopeOffFixture>;

    internal class RowsWithReplacedHook(RecordedService service) : RowsBase(service), IClassFixture<ScopeOffHookFixture>;

    internal class RowsWithPerTestScope(RecordedService service) : RowsBase(service), IClassFixture<ScopeOnFixture>;

    internal abstract class RowsOfATestBedBase<TFixture>(TFixture fixture, RecordedService service) : TestBed<TFixture>(fixture)
        where TFixture : TestBedFixture
    {
        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public Task Test(int row) => UseServiceAsync(service, row);

        // The last step of the cleanup.
        protected override void Clear() => service.Use("cleanup");
    }

    internal class RowsOfATestBed(ScopeOffFixture fixture, RecordedService service)
        : RowsOfATestBedBase<ScopeOffFixture>(fixture, service);

    internal class RowsOfATestBedWithReplacedHook(ScopeOffHookFixture fixture, RecordedService service)
        : RowsOfATestBedBase<ScopeOffHookFixture>(fixture, service);

    internal abstract class LateRowsBase(RecordedService service) : IAsyncDisposable
    {
        // The rows are found while the test case runs, so they share a test case but are still separate tests.
        [Theory(DisableDiscoveryEnumeration = true)]
        [InlineData(1)]
        [InlineData(2)]
        public Task Test(int row) => UseServiceAsync(service, row);

        public ValueTask DisposeAsync() => UseServiceForCleanupAsync(service);
    }

    internal class LateRows(RecordedService service) : LateRowsBase(service), IClassFixture<ScopeOffFixture>;

    internal class LateRowsWithReplacedHook(RecordedService service) : LateRowsBase(service), IClassFixture<ScopeOffHookFixture>;

    private static async Task UseServiceAsync(RecordedService service, int row)
    {
        Assert.InRange(row, 1, 2);
        await Task.Yield();
        service.Use("test");
    }

    private static async ValueTask UseServiceForCleanupAsync(RecordedService service)
    {
        await Task.Yield();
        service.Use("cleanup");
    }

    /// <summary>
    /// xUnit.net does not dispose an instance whose constructor or InitializeAsync failed, and the notification of
    /// <see cref="TestBedFixture"/> can be replaced. The assembly's own fixture releases the scope in every case.
    /// </summary>
    [Theory]
    [InlineData(typeof(ConstructorThrows))]
    [InlineData(typeof(ConstructorThrowsAndHookIsReplaced))]
    [InlineData(typeof(InitializeThrows))]
    [InlineData(typeof(InitializeThrowsAndHookIsReplaced))]
    [InlineData(typeof(ConstructorThrowsAndGenericFixtureReplacesTheHook))]
    [InlineData(typeof(ConstructorThrowsWithPropertyInjectionAndReplacedHook))]
    public async Task SetupFails_ScopeIsReleasedWithTheTest(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        run.AssertFailedWith("Setup failed.");
        Assert.Equal(["service 1 created", "service 1 released", "fixture disposed"], run.Events);
    }

    internal abstract class ConstructorThrowsBase
    {
        protected ConstructorThrowsBase(RecordedService service)
        {
            Assert.False(service.IsDisposed);
            throw new InvalidOperationException("Setup failed.");
        }

        [Fact]
        public void Test() => Assert.Fail("The test ran.");
    }

    internal class ConstructorThrows(RecordedService service) : ConstructorThrowsBase(service), IClassFixture<ScopeOffFixture>;

    internal class ConstructorThrowsAndHookIsReplaced(RecordedService service)
        : ConstructorThrowsBase(service), IClassFixture<ScopeOffHookFixture>;

    /// <summary>The declaration of the fixture does not say which type it is. Only the constructor parameter does.</summary>
    [Collection(CollectionWithAGenericHookFixture<object>.Name)]
    internal class ConstructorThrowsAndGenericFixtureReplacesTheHook(GenericHookFixture<string> fixture, RecordedService service)
        : ConstructorThrowsBase(service)
    {
        public GenericHookFixture<string> Fixture { get; } = fixture;
    }

    /// <summary>Without the assembly attribute, this scope lasts until the fixture is disposed.</summary>
    internal class ConstructorThrowsWithPropertyInjectionAndReplacedHook : TestBedWithDI<ScopeOnHookFixture>
    {
        public ConstructorThrowsWithPropertyInjectionAndReplacedHook(ScopeOnHookFixture fixture) : base(fixture)
            => throw new InvalidOperationException("Setup failed.");

        [Inject(Required = true)] private RecordedService Service { get; set; } = null!;

        [Fact]
        public void Test() => Service.Use("test");
    }

    internal abstract class InitializeThrowsBase(RecordedService service) : IAsyncLifetime
    {
        public ValueTask InitializeAsync() => throw new InvalidOperationException("Setup failed.");

        public ValueTask DisposeAsync() => default;

        [Fact]
        public void Test() => service.Use("test");
    }

    internal class InitializeThrows(RecordedService service) : InitializeThrowsBase(service), IClassFixture<ScopeOffFixture>;

    internal class InitializeThrowsAndHookIsReplaced(RecordedService service)
        : InitializeThrowsBase(service), IClassFixture<ScopeOffHookFixture>;

    /// <summary>So that cleanup which needs the services of the test belongs in the test class, not in a fixture.</summary>
    [Fact]
    public async Task ScopeIsReleasedBeforeOtherFixturesAreToldThatTheTestFinished()
    {
        var run = await InnerTestRun.RunAsync(typeof(HasOtherHooks));

        run.AssertPassed();
        Assert.Equal(
            [
                "service 1 created", "test uses service 1", "service 1 released",
                "collection fixture told that the test finished", "class fixture told that the test finished",
                "fixture disposed",
            ],
            run.Events);
    }

    [Collection(CollectionWithAHook.Name)]
    internal class HasOtherHooks(RecordedService service) : IClassFixture<ScopeOffFixture>, IClassFixture<ClassHook>
    {
        [Fact]
        public void Test() => service.Use("test");
    }

    /// <summary>Without the assembly attribute, these scopes last until the fixture is disposed.</summary>
    [Theory]
    [InlineData(typeof(UsesGetScopedService))]
    [InlineData(typeof(UsesGetScopedServiceOfAGenericFixture))]
    [InlineData(typeof(ReplacesDisposeAsync))]
    public async Task OtherScopesOfAFixtureWithReplacedHook_AreReleasedWithTheTestCase(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        run.AssertPassed();
        Assert.Equal(["service 1 created", "test uses service 1", "service 1 released", "fixture disposed"], run.Events);
    }

    internal class UsesGetScopedService(ScopeOffHookFixture fixture, ITestOutputHelper output) : IClassFixture<ScopeOffHookFixture>
    {
        [Fact]
        public void Test() => fixture.GetScopedService<RecordedService>(output)!.Use("test");
    }

    [Collection(CollectionWithAGenericHookFixture<object>.Name)]
    internal class UsesGetScopedServiceOfAGenericFixture(GenericHookFixture<string> fixture, ITestOutputHelper output)
    {
        [Fact]
        public void Test() => fixture.GetScopedService<RecordedService>(output)!.Use("test");
    }

    /// <summary>The base class releases the scopes in its own method, which does not run here.</summary>
    internal class ReplacesDisposeAsync(ScopeOffHookFixture fixture) : TestBedWithDI<ScopeOffHookFixture>(fixture), IAsyncDisposable
    {
        [Fact]
        public void Test() => GetScopedService<RecordedService>()!.Use("test");

        public new ValueTask DisposeAsync() => default;
    }

    /// <summary>
    /// For example a transaction that the fixture rolls back after each test. Test classes that exist before constructor
    /// injection is turned on must keep working.
    /// </summary>
    [Fact]
    public async Task NothingIsInjected_FixtureCanStillUseItsScopedServicesWhenTheTestFinished()
    {
        var run = await InnerTestRun.RunAsync(typeof(LeavesEverythingToTheFixture));

        run.AssertPassed();
        Assert.Equal(["service 1 created", "hook uses service 1", "service 1 released", "fixture disposed"], run.Events);
    }

    internal class LeavesEverythingToTheFixture : IClassFixture<UsesAServiceInItsHookFixture>
    {
        [Fact]
        public void Test() { }
    }

    /// <summary>xUnit.net creates such a fixture on demand. Looking for scopes to release must not be a demand.</summary>
    [Fact]
    public async Task TestIsSkipped_GenericFixtureIsNotCreated()
    {
        var run = await InnerTestRun.RunAsync(typeof(IsSkipped));

        Assert.IsType<ITestSkipped>(Assert.Single(run.Results), exactMatch: false);
        Assert.Empty(run.Events);
    }

    [Collection(CollectionWithAGenericHookFixture<object>.Name)]
    internal class IsSkipped(GenericHookFixture<string> fixture)
    {
        [Fact(Skip = "The fixture would start a container, for example.")]
        public void Test() => Assert.NotNull(fixture);
    }

    [Theory]
    [InlineData(typeof(ServiceFailsToDispose), new[] { ThrowingOnDisposeService.Message })]
    [InlineData(typeof(ServiceFailsToDisposeAndHookIsReplaced), new[] { ThrowingOnDisposeService.Message })]
    [InlineData(typeof(TestAndDisposalFail), new[] { "Test failed.", ThrowingOnDisposeService.Message })]
    public async Task ServiceFailsToDispose_TestFailsAndEverythingIsReported(Type testClass, string[] messages)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        Assert.All(messages, message => Assert.Contains(message, run.FailureMessages));
    }

    internal abstract class DisposalFailsBase(ThrowingOnDisposeService failing, bool testFails)
    {
        [Fact]
        public void Test()
        {
            Assert.NotNull(failing);
            if (testFails)
            {
                Assert.Fail("Test failed.");
            }
        }
    }

    internal class ServiceFailsToDispose(ThrowingOnDisposeService failing)
        : DisposalFailsBase(failing, testFails: false), IClassFixture<ScopeOffFixture>;

    internal class ServiceFailsToDisposeAndHookIsReplaced(ThrowingOnDisposeService failing)
        : DisposalFailsBase(failing, testFails: false), IClassFixture<ScopeOffHookFixture>;

    internal class TestAndDisposalFail(ThrowingOnDisposeService failing)
        : DisposalFailsBase(failing, testFails: true), IClassFixture<ScopeOffFixture>;

    [Fact]
    public async Task TestTimesOut_ScopeIsReleased()
    {
        var run = await InnerTestRun.RunAsync(typeof(TimesOut));

        Assert.IsType<ITestFailed>(Assert.Single(run.Results), exactMatch: false);
        Assert.Equal(["service 1 created", "test uses service 1", "service 1 released", "fixture disposed"], run.Events);
    }

    internal class TimesOut(RecordedService service) : IClassFixture<ScopeOffHookFixture>
    {
#pragma warning disable xUnit1069 // Ending the test after its timeout, while the run goes on, can add errors to the run.
        // Long enough for the test to start first, also on a busy machine.
        [Fact(Timeout = 1000)]
        public async Task Test()
        {
            service.Use("test");
            await new TaskCompletionSource().Task;
        }
#pragma warning restore xUnit1069
    }

    [Theory]
    [InlineData(typeof(ParallelRows))]
    [InlineData(typeof(ParallelRowsWithReplacedHook))]
    public async Task ParallelTests_NeverShareAServiceOrLoseTheirOwn(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass, ParallelMode.All);

        run.AssertPassed(count: 2 * ParallelRowsBase.Count);
        // Two events for each test, and nothing left for the fixture to release.
        Assert.Equal(4 * ParallelRowsBase.Count + 1, run.Events.Length);
        Assert.Equal("fixture disposed", run.Events[^1]);
        var alive = 0;
        Assert.True(run.Events.Max(entry => alive += entry.EndsWith("created") ? 1 : -1) > 1, "The tests did not run in parallel.");
    }

    internal abstract class ParallelRowsBase(RecordedService service, RecordedService same, IServiceProvider services) : IAsyncDisposable
    {
        public const int Count = 1000;

        public static IEnumerable<TheoryDataRow<int>> All => Enumerable.Range(0, Count).Select(row => new TheoryDataRow<int>(row));

        [Theory]
        [MemberData(nameof(All))]
        public Task Test(int row) => HoldServiceAsync(row);

        [Theory]
        [MemberData(nameof(All), DisableDiscoveryEnumeration = true)]
        public Task LateTest(int row) => HoldServiceAsync(row);

        private async Task HoldServiceAsync(int row)
        {
            Assert.True(service.TryClaim(), "Another test has the same service.");
            Assert.Same(service, same);
            await Task.Delay(1 + (row % 4), TestContext.Current.CancellationToken);
            Assert.Same(service, services.GetService<RecordedService>());
            Assert.False(service.IsDisposed);
        }

        public async ValueTask DisposeAsync()
        {
            await Task.Yield();
            Assert.False(service.IsDisposed);
        }
    }

    internal class ParallelRows(RecordedService service, RecordedService same, IServiceProvider services)
        : ParallelRowsBase(service, same, services), IClassFixture<ScopeOffFixture>;

    internal class ParallelRowsWithReplacedHook(RecordedService service, RecordedService same, IServiceProvider services)
        : ParallelRowsBase(service, same, services), IClassFixture<ScopeOffHookFixture>;

    /// <summary>Identical rows are separate tests, but xUnit.net gives them the same unique ID.</summary>
    [Theory]
    [InlineData(typeof(IdenticalRows))]
    [InlineData(typeof(IdenticalRowsWithReplacedHook))]
    public async Task ParallelTestsWithTheSameId_DoNotReleaseEachOthersServices(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass, ParallelMode.All);

        run.AssertPassed(count: 2);
        Assert.Single(run.Results.Select(result => result.TestUniqueID).Distinct());
        Assert.Equal("fixture disposed", run.Events[^1]);
    }

    internal abstract class IdenticalRowsBase(RecordingFixture fixture, RecordedService service)
    {
#pragma warning disable xUnit1025 // The duplicate is the point.
        [Theory]
        [InlineData(1)]
        [InlineData(1)]
#pragma warning restore xUnit1025
        public async Task Test(int row)
        {
            Assert.Equal(1, row);

            // One test ends as soon as both are running. The other goes on until that one's service was released.
            var isSecond = await fixture.BothTestsAreRunning.SignalAndWaitAsync();
            Assert.True(service.TryClaim(), "The other test has the same service.");
            if (isSecond)
            {
                Assert.True(SpinWait.SpinUntil(AnyServiceWasReleased, TimeSpan.FromSeconds(10)));
                Assert.False(service.IsDisposed);
            }
        }

        private static bool AnyServiceWasReleased() => InnerTestRun.Current.Events.Any(entry => entry.EndsWith("released"));
    }

    internal class IdenticalRows(ScopeOffFixture fixture, RecordedService service)
        : IdenticalRowsBase(fixture, service), IClassFixture<ScopeOffFixture>;

    internal class IdenticalRowsWithReplacedHook(ScopeOffHookFixture fixture, RecordedService service)
        : IdenticalRowsBase(fixture, service), IClassFixture<ScopeOffHookFixture>;
}
