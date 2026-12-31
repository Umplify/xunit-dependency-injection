using Xunit.Microsoft.DependencyInjection.Tests;
using Xunit.Sdk;

namespace Xunit.Microsoft.DependencyInjection.AspNetCore.Tests;

#pragma warning disable xUnit1000 // The classes that InnerTestRun runs must not be found by the real run.

/// <summary>
/// Checks that the fixture works with everything that takes a <see cref="TestBedFixture"/>, in runs by xUnit.net itself.
/// </summary>
public class InATestRunTests
{
    [Fact]
    public async Task LogsOfARequest_GoToTheTestThatSentIt_EvenIfTestsRunInParallel()
    {
        var run = await InnerTestRun.RunAsync(typeof(LogsInParallel), ParallelMode.All);

        Assert.All(run.Results, result => Assert.IsType<ITestPassed>(result, exactMatch: false));
        Assert.Equal(40, run.Results.Length);
        Assert.All(run.Results, result => Assert.Equal(6, result.Output.Split("Information").Length - 1));
        // Otherwise this test shows nothing.
        Assert.True(run.Events.Max(int.Parse) > 1, "The tests did not run in parallel.");
    }

    [Fact]
    public async Task TestScopeAndServiceData_AreReleasedWhileTheApplicationIsRunning()
    {
        var run = await InnerTestRun.RunAsync(typeof(UsesScopes));

        Assert.All(run.Results, result => Assert.IsType<ITestPassed>(result, exactMatch: false));
        Assert.Equal(3, run.Results.Length);
        // One for the rows, then one for each row.
        Assert.Equal(["test", "test", "scopes released: 3", "worker stopped"], run.Events);
    }

    [Fact]
    public async Task ApplicationDoesNotStart_TestsFailWithTheReason()
    {
        var run = await InnerTestRun.RunAsync(typeof(UsesAnApplicationThatDoesNotStart));

        Assert.Contains("No connection string.", string.Join(Environment.NewLine, run.FailureMessages));
    }

    [Fact]
    public async Task OverrideOfInitializeAsyncWithoutTheBaseCall_IsNamedAsTheReason()
    {
        var run = await InnerTestRun.RunAsync(typeof(UsesAFixtureThatSkipsTheBaseMethod));

        Assert.Contains("An override of it must call the base method.", string.Join(Environment.NewLine, run.FailureMessages));
    }

    internal class LogsInParallel(QuietFixture fixture) : TestBedWithDI<QuietFixture>(fixture)
    {
        private static int _running;

        public static TheoryData<int> Numbers => [.. Enumerable.Range(100, 40)];

        [Theory, MemberData(nameof(Numbers))]
        public async Task Test(int number)
        {
            InnerTestRun.Current.Record(Interlocked.Increment(ref _running).ToString());
            // Shared by all tests, so nothing in the client says which test uses it.
            await Task.WhenAll(Enumerable.Range(0, 3).Select(i => _fixture.Client.GetAsync($"/log/{number}-{i}", TestContext.Current.CancellationToken)));
            Interlocked.Decrement(ref _running);

            foreach (var i in Enumerable.Range(0, 3))
            {
                Assert.Contains($"{number}-{i} before", _testOutputHelper.Output);
                Assert.Contains($"{number}-{i} after", _testOutputHelper.Output);
            }
        }
    }

    [TestMethodOrderer(typeof(TestsOrder.TestPriorityOrderer))]
    internal class UsesScopes(RecordingFixture fixture) : TestBedWithDI<RecordingFixture>(fixture)
    {
        [Inject(Required = true)] private ScopedService Service { get; set; } = null!;

        [Inject(Required = true)] private IGreeter Greeter { get; set; } = null!;

        private static IEnumerable<(int, string)> Rows(IGreeter greeter, ScopedService service) => [(1, greeter.Greet()), (2, service.Id.ToString())];

        [Theory, TestOrder(1), ServiceData(nameof(Rows))]
        public async Task RowsAndProperties(int row, string value)
        {
            Assert.NotEqual(row == 1, Guid.TryParse(value, out _));
            InnerTestRun.Current.Record("test");
            Assert.Same(Service, GetService<ScopedService>());
            Assert.Same(_fixture.GetService<IGreeter>(), Greeter);
            Assert.Equal(Greeter.Greet(), await _fixture.CreateClient().GetStringAsync("/", TestContext.Current.CancellationToken));
        }

        [Fact, TestOrder(2)]
        public void OtherTest()
            => InnerTestRun.Current.Record($"scopes released: {_fixture.GetService<AppEvents>()!.All.Count(text => text == "scoped service disposed")}");
    }

    internal class UsesAnApplicationThatDoesNotStart : IClassFixture<FailingFixture>
    {
        [Fact]
        public void Test() { }
    }

    internal class UsesAFixtureThatSkipsTheBaseMethod(NotStartedFixture fixture) : TestBed<NotStartedFixture>(fixture)
    {
        [Fact]
        public void Test() => _fixture.CreateClient();
    }

    /// <summary>The application logs only what <c>/log</c> writes.</summary>
    internal class QuietFixture : TestBedWebApplicationFixture<Program>
    {
        public HttpClient Client => field ??= CreateClient();
    }

    internal class RecordingFixture : TestBedWebApplicationFixture<Program>
    {
        protected override ValueTask DisposeAsyncCore()
        {
            InnerTestRun.Current.Record(GetService<AppEvents>()!.All.Last(text => text.StartsWith("worker")));
            return default;
        }
    }

    internal class FailingFixture : TestBedWebApplicationFixture<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseSetting("Mode", "FailBeforeBuild");
    }

    internal class NotStartedFixture : TestBedWebApplicationFixture<Program>
    {
        public override ValueTask InitializeAsync() => default;
    }
}

/// <summary>What application code sees of the test that sent the request.</summary>
public class RequestContextTests(RequestContextTests.Fixture fixture) : TestBedWithDI<RequestContextTests.Fixture>(fixture)
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task ApplicationCode_ReachesTheRunningTest(int row)
    {
        Assert.InRange(row, 1, 2);
        var testName = await _fixture.CreateClient().GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(TestContext.Current.Test!.TestDisplayName, testName);
    }

    [Fact]
    public async Task ConfigureOutputLogger_AppliesToTheLogsOfTheApplication()
    {
        await _fixture.CreateClient().GetAsync("/log/message", TestContext.Current.CancellationToken);

        Assert.Contains("Information : message after :: time", _testOutputHelper.Output);
    }

    /// <summary>A request has its own scope, as in the running application.</summary>
    [Fact]
    public async Task ScopeOfTheTest_IsNotTheScopeOfARequest()
        => Assert.NotEqual($"\"{GetService<ScopedService>()!.Id}\"", await _fixture.CreateClient().GetStringAsync("/scoped", TestContext.Current.CancellationToken));

    public class Fixture : TestBedWebApplicationFixture<Program>
    {
        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services.AddSingleton<IGreeter, TestNameGreeter>();

        protected override void ConfigureOutputLogger(Logging.OutputLoggerOptions options)
        {
            options.IncludeCategory = false;
            options.TimestampFormat = "'time'";
        }
    }

    private sealed class TestNameGreeter(ITestContextAccessor accessor) : IGreeter
    {
        public string Greet() => accessor.Current.Test!.TestDisplayName;
    }
}
