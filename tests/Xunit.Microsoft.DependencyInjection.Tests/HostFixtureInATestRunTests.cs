using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Xunit.Sdk;

namespace Xunit.Microsoft.DependencyInjection.Tests;

#pragma warning disable xUnit1000 // The classes that InnerTestRun runs must not be found by the real run.

/// <summary>
/// Checks that a <see cref="TestBedHostFixture"/> works with everything that takes a <see cref="TestBedFixture"/>, in
/// runs by xUnit.net itself.
/// </summary>
public class HostFixtureInATestRunTests
{
    [Fact]
    public async Task PerTestScopeAndHostedService_AreReleasedInOrder()
    {
        var run = await InnerTestRun.RunAsync(typeof(UsesTheTestScope));

        Assert.All(run.Results, result => Assert.IsType<ITestPassed>(result, exactMatch: false));
        Assert.Equal(
            [
                "host started",
                "service 1 created", "test uses service 1", "cleanup uses service 1", "service 1 released",
                "service 2 created", "test uses service 2", "cleanup uses service 2", "service 2 released",
                "host stopped", "fixture disposed",
            ],
            run.Events);
    }

    [Fact]
    public async Task ServicesInTheoryData_AreReleasedWithTheTheory_WhileTheHostIsRunning()
    {
        var run = await InnerTestRun.RunAsync(typeof(UsesServiceData));

        Assert.All(run.Results, result => Assert.IsType<ITestPassed>(result, exactMatch: false));
        Assert.Equal(
            [
                "host started",
                "service 1 created", "row 1 uses service 1", "row 2 uses service 1", "service 1 released",
                "other test",
                "host stopped", "fixture disposed",
            ],
            run.Events);
    }

    [Theory]
    [InlineData(typeof(InjectsAScopedServiceWithoutAScope), "Cannot resolve scoped service")]
    [InlineData(typeof(UsesAFixtureThatDoesNotStart), "The port is taken.")]
    [InlineData(typeof(UsesAFixtureThatSkipsTheBaseMethod), "An override of it must call the base method.")]
    public async Task Failure_NamesTheReason(Type testClass, string message)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        Assert.Contains(message, string.Join(Environment.NewLine, run.FailureMessages));
    }

    internal class UsesTheTestScope(RecordingHostFixture fixture) : TestBedWithDI<RecordingHostFixture>(fixture)
    {
        [Inject(Required = true)] private RecordedService Service { get; set; } = null!;

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public void Test(int row)
        {
            Assert.InRange(row, 1, 2);
            Service.Use("test");
        }

        protected override void Clear() => Service.Use("cleanup");
    }

    // Without a scope for each test, so the host would refuse to resolve the service from its root container.
    [TestMethodOrderer(typeof(TestsOrder.TestPriorityOrderer))]
    internal class UsesServiceData : IClassFixture<HostFixtureWithoutTestScope>
    {
        private static IEnumerable<(int, RecordedService)> Rows(RecordedService service) => [(1, service), (2, service)];

        [Theory, TestOrder(1), ServiceData(nameof(Rows))]
        public void Test(int row, RecordedService service) => service.Use($"row {row}");

        [Fact, TestOrder(2)]
        public void OtherTest() => InnerTestRun.Current.Record("other test");
    }

    internal class InjectsAScopedServiceWithoutAScope(HostFixtureWithoutTestScope fixture)
        : TestBedWithDI<HostFixtureWithoutTestScope>(fixture)
    {
        [Inject(Required = true)] private RecordedService Service { get; set; } = null!;

        [Fact]
        public void Test() => Service.Use("test");
    }

    internal class UsesAFixtureThatDoesNotStart : IClassFixture<FailingHostFixture>
    {
        [Fact]
        public void Test() { }
    }

    internal class UsesAFixtureThatSkipsTheBaseMethod(NotStartedHostFixture fixture) : TestBed<NotStartedHostFixture>(fixture)
    {
        [Fact]
        public void Test() => _fixture.GetService<IHost>();
    }

    /// <summary>Leaves <see cref="TestBedFixture.UsePerTestScope"/> alone, so that these tests also pin its default.</summary>
    internal class RecordingHostFixture : TestBedHostFixture
    {
        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services.AddScoped<RecordedService>().AddHostedService<RunRecorder>();

        protected override ValueTask DisposeAsyncCore()
        {
            InnerTestRun.Current.Record("fixture disposed");
            return default;
        }
    }

    internal class HostFixtureWithoutTestScope : RecordingHostFixture
    {
        protected override bool UsePerTestScope => false;
    }

    internal class FailingHostFixture : TestBedHostFixture
    {
        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services.AddSingleton<IHostedService>(new RecordingHostedService("service", [], new InvalidOperationException("The port is taken.")));
    }

    internal class NotStartedHostFixture : TestBedHostFixture
    {
        protected override void AddServices(IServiceCollection services, IConfiguration configuration) { }

        public override ValueTask InitializeAsync() => default;
    }

    private sealed class RunRecorder : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => Record("host started");

        public Task StopAsync(CancellationToken cancellationToken) => Record("host stopped");

        private static Task Record(string message)
        {
            InnerTestRun.Current.Record(message);
            return Task.CompletedTask;
        }
    }
}

/// <summary>Two tests, because the container is built only once.</summary>
public class HostFixtureOutputTests(HostFixtureOutputTests.LoggingHostFixture fixture)
    : TestBedWithDI<HostFixtureOutputTests.LoggingHostFixture>(fixture)
{
    [Inject(Required = true)] private ILogger<HostFixtureOutputTests> Logger { get; set; } = null!;

    [Inject(Required = true)] private ITestContextAccessor TestContextAccessor { get; set; } = null!;

    [Fact]
    public void Logs_GoToTheOutputOfTheTest() => AssertLogged("first");

    [Fact]
    public void Logs_OfALaterTest_GoToItsOwnOutput() => AssertLogged("second");

    private void AssertLogged(string message)
    {
        Logger.LogInformation("{Message}", message);

        Assert.Contains($"Information : {message} :: time", _testOutputHelper.Output);
        Assert.Same(TestContext.Current.Test, TestContextAccessor.Current.Test);
    }

    public class LoggingHostFixture : TestBedHostFixture
    {
        protected override void AddServices(IServiceCollection services, IConfiguration configuration) { }

        protected override void ConfigureOutputLogger(Logging.OutputLoggerOptions options)
        {
            options.IncludeCategory = false;
            options.TimestampFormat = "'time'";
        }
    }
}
