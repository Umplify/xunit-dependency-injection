using Xunit.Sdk;
using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Tests;

#pragma warning disable xUnit1000 // The classes that InnerTestRun runs must not be found by the real run.

/// <summary>
/// Checks how long the services behind <see cref="ServiceDataAttribute"/> live: until all tests of the theory have
/// finished, and no longer.
/// </summary>
public class ServiceDataScopeTests
{
    [Theory]
    [InlineData(typeof(TheoriesWithAScopeOffFixture))]
    [InlineData(typeof(TheoriesWithAScopeOffHookFixture))]
    [InlineData(typeof(TheoriesWithAScopeOnFixture))]
    public async Task Services_LiveUntilTheTheoryHasFinished(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        AssertPassed(run, count: 4);
        Assert.Equal(
            [
                "service 1 created", "row 1 uses service 1", "row 2 uses service 1", "service 1 released",
                "service 2 created", "row 1 uses service 2", "row 2 uses service 2", "service 2 released",
                "fixture disposed",
            ],
            run.Events);
    }

    internal abstract class TwoTheories<TFixture> : IClassFixture<TFixture>
        where TFixture : class
    {
        public static IEnumerable<object[]> Rows(RecordedService service) => [[1, service], [2, service]];

        [Theory, ServiceData(nameof(Rows))]
        public void First(int row, RecordedService service) => service.Use($"row {row}");

        [Theory, ServiceData(nameof(Rows))]
        public void Second(int row, RecordedService service) => service.Use($"row {row}");
    }

    internal class TheoriesWithAScopeOffFixture : TwoTheories<ScopeOffFixture>;

    internal class TheoriesWithAScopeOffHookFixture : TwoTheories<ScopeOffHookFixture>;

    internal class TheoriesWithAScopeOnFixture : TwoTheories<ScopeOnFixture>;

    internal class TheoriesWithAMethodHookFixture : TwoTheories<MethodHookFixture>;

    [Fact]
    public async Task ParallelTests_AllFinishBeforeTheRelease()
    {
        var run = await InnerTestRun.RunAsync(typeof(ParallelTheories), ParallelMode.All);

        AssertPassed(run, count: 60);
        Assert.Equal(2, run.Events.Count(entry => entry.EndsWith(" released")));
        Assert.DoesNotContain(run.Events, entry => entry.Contains("disposed service"));
        Assert.Equal("fixture disposed", run.Events[^1]);
    }

    internal class ParallelTheories : IClassFixture<ScopeOffFixture>
    {
        public static async IAsyncEnumerable<(int, RecordedService)> Rows(RecordedService service)
        {
            for (var row = 0; row < 30; row++)
            {
                await Task.Yield();
                yield return (row, service);
            }
        }

        [Theory, ServiceData(nameof(Rows))]
        public Task First(int row, RecordedService service) => UseAsync(row, service);

        [Theory, ServiceData(nameof(Rows))]
        public Task Second(int row, RecordedService service) => UseAsync(row, service);

        private static async Task UseAsync(int row, RecordedService service)
        {
            await Task.Delay(1 + (row % 7), TestContext.Current.CancellationToken);
            service.Use($"row {row}");
        }
    }

    /// <summary>A value in a row can use the services when the test reads it.</summary>
    [Fact]
    public async Task LazyValueInARow_CanStillUseTheServices()
    {
        var run = await InnerTestRun.RunAsync(typeof(HasALazyValue));

        AssertPassed(run, count: 1);
        Assert.Equal(["service 1 created", "value uses service 1", "service 1 released", "fixture disposed"], run.Events);
    }

    internal class HasALazyValue : IClassFixture<ScopeOffFixture>
    {
        public static IEnumerable<object[]> Rows(RecordedService service) => [[Lazy(service)]];

        private static IEnumerable<int> Lazy(RecordedService service)
        {
            service.Use("value");
            yield return 1;
        }

        [Theory, ServiceData(nameof(Rows))]
        public void Test(IEnumerable<int> value) => Assert.Equal([1], value);
    }

    /// <summary>xUnit.net reports such a theory as one failed test, without telling fixtures about a test or test case.</summary>
    [Theory]
    [InlineData(typeof(ThrowsHalfway))]
    [InlineData(typeof(AnotherAttributeThrows))]
    [InlineData(typeof(CannotCreateTheSecondService))]
    public async Task RowsThatCannotBeRead_ServicesAreReleasedWithTheTheory(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        Assert.Single(run.Results.OfType<ITestFailed>());
        Assert.Single(run.Results.OfType<ITestPassed>());
        var created = run.Events.Count(entry => entry.EndsWith(" created"));
        Assert.True(created >= 2, $"Both theories need a service, but this happened: {string.Join(", ", run.Events)}.");
        Assert.Equal(created, run.Events.Count(entry => entry.EndsWith(" released")));
        // The fixture would release what is left after this.
        Assert.Equal("fixture disposed", run.Events[^1]);
    }

    internal abstract class HasAnotherTheory : IClassFixture<ScopeOffFixture>
    {
        public static IEnumerable<object[]> Rows(RecordedService service) => [[service]];

        [Theory, ServiceData(nameof(Rows))]
        public void Another(RecordedService service) => service.Use("another");
    }

    internal class ThrowsHalfway : HasAnotherTheory
    {
        public static async IAsyncEnumerable<object[]> Broken(RecordedService service)
        {
            yield return [service];
            await Task.Yield();
            throw new InvalidOperationException("Halfway.");
        }

        [Theory, ServiceData(nameof(Broken))]
        public void Test(RecordedService service) => service.Use("test");
    }

    internal class AnotherAttributeThrows : HasAnotherTheory
    {
        public static IEnumerable<object[]> Broken() => throw new InvalidOperationException("Another attribute.");

        [Theory, ServiceData(nameof(Rows)), ServiceData(nameof(Broken))]
        public void Test(RecordedService service) => service.Use("test");
    }

    internal class CannotCreateTheSecondService : HasAnotherTheory
    {
        public static IEnumerable<object[]> Broken(RecordedService service, UnregisteredService other) => [[service, other]];

        [Theory, ServiceData(nameof(Rows)), ServiceData(nameof(Broken))]
        public void Test(RecordedService service, UnregisteredService? other = null) => service.Use($"test {other}");
    }

    [Fact]
    public async Task EachAttribute_HasItsOwnScope()
    {
        var run = await InnerTestRun.RunAsync(typeof(HasTwoAttributes));

        AssertPassed(run, count: 2);
        Assert.Equal(
            [
                "service 1 created", "service 2 created", "test uses service 1", "test uses service 2",
                "service 2 released", "service 1 released", "fixture disposed",
            ],
            run.Events);
    }

    internal class HasTwoAttributes : IClassFixture<ScopeOffFixture>
    {
        public static IEnumerable<object[]> One(RecordedService service) => [[service]];
        public static IEnumerable<object[]> Two(RecordedService service) => [[service]];

        [Theory, ServiceData(nameof(One)), ServiceData(nameof(Two))]
        public void Test(RecordedService service) => service.Use("test");
    }

    /// <summary>The rows are not read during a test, so their scope is not the one of <see cref="TestBedFixture.UsePerTestScope"/>.</summary>
    [Fact]
    public async Task ScopeOfTheRows_IsNotTheScopeOfATest()
    {
        var run = await InnerTestRun.RunAsync(typeof(AlsoInjectsAProperty));

        AssertPassed(run, count: 1);
        Assert.Equal(
            ["service 1 created", "service 2 created", "row uses service 1", "property uses service 2", "service 2 released", "service 1 released", "fixture disposed"],
            run.Events);
    }

    internal class AlsoInjectsAProperty(ScopeOnFixture fixture) : TestBedWithDI<ScopeOnFixture>(fixture)
    {
        public static IEnumerable<object[]> Rows(RecordedService service) => [[service]];

        [Inject(Required = true)] private RecordedService Property { get; set; } = null!;

        [Theory, ServiceData(nameof(Rows))]
        public void Test(RecordedService service)
        {
            service.Use("row");
            Property.Use("property");
        }
    }

    /// <summary>A fixture that replaces the notification keeps the services until it is disposed itself.</summary>
    [Fact]
    public async Task FixtureReplacesTheNotification_ServicesAreReleasedWithTheFixture()
    {
        var run = await InnerTestRun.RunAsync(typeof(TheoriesWithAMethodHookFixture));

        AssertPassed(run, count: 4);
        Assert.Equal(["fixture disposed", "service 1 released", "service 2 released"], [run.Events[^3], .. run.Events[^2..].Order()]);
    }

    internal class MethodHookFixture : ScopeOffFixture, INotifyTestMethodLifecycleAsync
    {
        public ValueTask OnTestMethodStartingAsync(IXunitTestMethod testMethod) => default;

        public ValueTask OnTestMethodFinishedAsync(IXunitTestMethod testMethod) => default;
    }

    private static void AssertPassed(InnerTestRun run, int count)
    {
        Assert.All(run.Results, result => Assert.IsType<ITestPassed>(result, exactMatch: false));
        Assert.Equal(count, run.Results.Length);
    }
}
