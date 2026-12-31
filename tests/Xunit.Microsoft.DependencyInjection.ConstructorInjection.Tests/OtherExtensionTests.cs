using xRetry.v3;

namespace Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests;

#pragma warning disable xUnit1000 // The classes that InnerTestRun runs must not be found by the real run.

/// <summary>Checks that the test attributes of other xUnit.net extensions work without an adapter.</summary>
public class OtherExtensionTests
{
    /// <summary>xRetry runs every attempt as the same test, so a test that finished can still start again.</summary>
    [Fact]
    public async Task RetryFact_EachAttemptHasItsOwnScope()
    {
        var run = await InnerTestRun.RunAsync(typeof(PassesAtTheThirdAttempt));

        run.AssertPassed();
        Assert.Equal(
            [
                "service 1 created", "test uses service 1", "service 1 released",
                "service 2 created", "test uses service 2", "service 2 released",
                "service 3 created", "test uses service 3", "service 3 released",
                "fixture disposed",
            ],
            run.Events);
    }

    internal class PassesAtTheThirdAttempt(ScopeOffFixture fixture, RecordedService service) : TestBedWithDI<ScopeOffFixture>(fixture)
    {
        [RetryFact(3)]
        public void Test()
        {
            Assert.Same(service, GetService<RecordedService>());
            service.Use("test");
            Assert.Equal(3, InnerTestRun.Current.Events.Count(entry => entry.StartsWith("test uses")));
        }
    }

    [Fact]
    public async Task RetryTheory_EachAttemptHasItsOwnScope()
    {
        var run = await InnerTestRun.RunAsync(typeof(RowsThatPassAtTheSecondAttempt));

        run.AssertPassed(count: 2);
        AssertEachServiceIsReleasedBeforeTheNext(run, count: 4);
    }

    internal class RowsThatPassAtTheSecondAttempt(RecordedService service) : IClassFixture<ScopeOffHookFixture>
    {
        [RetryTheory(3)]
        [InlineData("first")]
        [InlineData("second")]
        public void Test(string row)
        {
            Assert.False(service.IsDisposed);
            service.Use(row);
            Assert.Equal(2, InnerTestRun.Current.Events.Count(entry => entry.StartsWith(row)));
        }
    }

    /// <summary>
    /// StaFact does not tell fixtures that a test finished, only that its test case did. That makes a difference for rows
    /// that share a test case and for its own retries: the scopes are separate, but they are released together.
    /// </summary>
    [Theory]
    [InlineData(typeof(LateRowsOnAUIThread), 2)]
    [InlineData(typeof(PassesAtTheThirdAttemptOnAUIThread), 3)]
    public async Task UITestsThatShareATestCase_HaveTheirOwnScopes_ReleasedWithTheTestCase(Type testClass, int count)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        // StaFact reports an attempt that will be repeated as skipped.
        Assert.DoesNotContain(run.Results, result => result is ITestFailed);
        Assert.IsType<ITestPassed>(run.Results[^1], exactMatch: false);
        var numbers = Enumerable.Range(1, count);
        Assert.Equal(
            numbers.SelectMany(number => new[] { $"service {number} created", $"test uses service {number}" }),
            run.Events[..(2 * count)]);
        Assert.Equal(numbers.Select(number => $"service {number} released"), run.Events[(2 * count)..^1].Order());
        Assert.Equal("fixture disposed", run.Events[^1]);
    }

    internal class LateRowsOnAUIThread(RecordedService service) : IClassFixture<ScopeOffFixture>
    {
        [UITheory(DisableDiscoveryEnumeration = true)]
        [InlineData(1)]
        [InlineData(2)]
        public void Test(int row)
        {
            Assert.InRange(row, 1, 2);
            service.Use("test");
        }
    }

    internal class PassesAtTheThirdAttemptOnAUIThread(RecordedService service) : IClassFixture<ScopeOffFixture>
    {
        [UIFact]
        [UISettings(MaxAttempts = 3)]
        public void Test()
        {
            service.Use("test");
            Assert.Equal(3, InnerTestRun.Current.Events.Count(entry => entry.StartsWith("test uses")));
        }
    }

    [Fact]
    public async Task UIFact_RunsOnItsThreadWithInjectedServices()
    {
        var run = await InnerTestRun.RunAsync(typeof(RunsOnAUIThread));

        run.AssertPassed();
        AssertEachServiceIsReleasedBeforeTheNext(run, count: 1);
    }

    internal class RunsOnAUIThread(RecordedService service) : IClassFixture<ScopeOffFixture>
    {
        [UIFact]
        public async Task Test()
        {
            var thread = Environment.CurrentManagedThreadId;
            await Task.Yield();
            Assert.Equal(thread, Environment.CurrentManagedThreadId);
            service.Use("test");
        }
    }

    [Fact]
    public async Task StaFact_RunsInItsApartmentWithInjectedServices()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has single-threaded apartments.");

        var run = await InnerTestRun.RunAsync(typeof(RunsInAnApartment));

        run.AssertPassed();
        AssertEachServiceIsReleasedBeforeTheNext(run, count: 1);
    }

    internal class RunsInAnApartment(RecordedService service) : IClassFixture<ScopeOffFixture>
    {
        [StaFact]
        public void Test()
        {
            Assert.Equal(ApartmentState.STA, Thread.CurrentThread.GetApartmentState());
            service.Use("test");
        }
    }

    /// <summary>
    /// The same without the assembly attribute. The fixture has to hear by itself that the test case finished, or the
    /// scopes of all tests would pile up until the fixture is disposed.
    /// </summary>
    [Theory]
    [InlineData(typeof(UITestsWithInjectedProperties))]
    [InlineData(typeof(UITestsWithGetScopedService))]
    public async Task ConstructorInjectionIsOff_ScopesOfUITestsAreReleasedWithTheTestCase(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass, assemblyFixtures: []);

        run.AssertPassed(count: 2);
        Assert.Equal(
            [
                "service 1 created", "test uses service 1", "service 1 released",
                "service 2 created", "test uses service 2", "service 2 released",
                "fixture disposed",
            ],
            run.Events);
    }

    internal class UITestsWithInjectedProperties(ScopeOnFixture fixture) : TestBedWithDI<ScopeOnFixture>(fixture)
    {
        [Inject] private RecordedService Service { get; set; } = null!;

        [UIFact]
        public void Test() => Service.Use("test");

        [UIFact]
        public void Another() => Service.Use("test");
    }

    internal class UITestsWithGetScopedService(ScopeOffFixture fixture) : TestBed<ScopeOffFixture>(fixture)
    {
        [UIFact]
        public void Test() => _fixture.GetScopedService<RecordedService>()!.Use("test");

        [UIFact]
        public void Another() => _fixture.GetScopedService<RecordedService>()!.Use("test");
    }

    [Fact]
    public async Task CombinatorialData_EachCombinationHasItsOwnScope()
    {
        var run = await InnerTestRun.RunAsync(typeof(HasCombinations));

        run.AssertPassed(count: 4);
        AssertEachServiceIsReleasedBeforeTheNext(run, count: 4);
    }

    internal class HasCombinations(RecordedService service) : IClassFixture<ScopeOffFixture>
    {
        [Theory]
        [CombinatorialData]
        public void Test(bool first, bool second) => service.Use($"{first} {second}");
    }

    private static void AssertEachServiceIsReleasedBeforeTheNext(InnerTestRun run, int count)
        => Assert.Equal(
            [.. Enumerable.Range(1, count).SelectMany(number => new[] { $"service {number} created", $"service {number} released" }), "fixture disposed"],
            run.Events.Where(entry => !entry.Contains(" uses ")));
}
