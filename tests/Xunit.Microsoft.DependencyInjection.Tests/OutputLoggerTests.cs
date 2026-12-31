using System.Globalization;
using Microsoft.Extensions.Logging;
using Xunit.Microsoft.DependencyInjection.Logging;

namespace Xunit.Microsoft.DependencyInjection.Tests;

public class OutputLoggerTests
{
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void DefaultFormat_OfADirectlyConstructedLogger_IsUnchanged(string culture)
    {
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        var helper = new RecordingOutputHelper();
        var logger = new OutputLogger("Pin", helper);

        AssertDefaultLine(() => logger.LogInformation("value {Value}", 1.5), () => Assert.Single(helper.Lines),
            "Information - Category: Pin : value 1.5 :: ");
    }

    [Fact]
    public void AnException_IsWrittenInFull_AfterTheDefaultLine()
    {
        var helper = new RecordingOutputHelper();
        var logger = new OutputLogger(helper);
        var exception = Assert.Throws<InvalidOperationException>(ThrowNested);

        // One write, so that messages logged in parallel cannot come between the line and its exception.
        AssertDefaultLine(() => logger.LogError(exception, "failed"), () => Assert.Single(helper.Lines),
            "Error - Category: Tests : failed :: ", Environment.NewLine + exception);

        Assert.Contains("System.InvalidOperationException: boom", helper.Output);
        Assert.Contains("System.ArgumentException: cause", helper.Output);
        Assert.Contains(nameof(ThrowNested), helper.Output);

        static void ThrowNested() => throw new InvalidOperationException("boom", new ArgumentException("cause"));
    }

    [Fact]
    public async Task AnException_IsWritten_ThroughAFixture_WithACustomFormat()
    {
        await using var fixture = new LoggingFixture(options =>
        {
            options.IncludeCategory = false;
            options.TimestampFormat = "'time'";
        });

        fixture.GetService<ILoggerFactory>()!.CreateLogger("Custom").LogError(new InvalidOperationException("boom"), "failed");

        Assert.Contains($"Error : failed :: time{Environment.NewLine}System.InvalidOperationException: boom",
            TestContext.Current.TestOutputHelper!.Output);
    }

    [Fact]
    public async Task DefaultFormat_ThroughAFixture_IsUnchanged_AndIgnoresScopes()
    {
        await using var fixture = new LoggingFixture();
        var logger = fixture.GetService<ILoggerFactory>()!.CreateLogger("Pin");

        using var scope = logger.BeginScope("ignored scope");

        AssertDefaultLine(() => logger.LogInformation("through the fixture"), () => Line("through the fixture"),
            "Information - Category: Pin : through the fixture :: ");
    }

    [Fact]
    public void LogLevelNone_WritesNothing()
    {
        var helper = new RecordingOutputHelper();
        var logger = new OutputLogger(helper);

        logger.Log(LogLevel.None, "never");

        Assert.False(logger.IsEnabled(LogLevel.None));
        Assert.True(logger.IsEnabled(LogLevel.Trace));
        Assert.Empty(helper.Lines);
    }

    [Fact]
    public async Task MinimumLevelNone_DisablesOutput()
    {
        await using var fixture = new LoggingFixture(options => options.MinimumLevel = LogLevel.None);
        var logger = fixture.GetService<ILoggerFactory>()!.CreateLogger("Off");

        logger.LogCritical("silenced");

        Assert.False(logger.IsEnabled(LogLevel.Critical));
        Assert.DoesNotContain("silenced", TestContext.Current.TestOutputHelper!.Output);
    }

    /// <summary>The container's own filters still apply: its default minimum level is Information.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DebugMessages_NeedTheContainersMinimumLevelToBeLowered(bool lowered)
    {
        await using var fixture = new LoggingFixture(options => options.MinimumLevel = LogLevel.Debug, lowered);

        fixture.GetService<ILoggerFactory>()!.CreateLogger("Levels").LogDebug("detail");

        Assert.Equal(lowered, TestContext.Current.TestOutputHelper!.Output.Contains("detail"));
    }

    [Fact]
    public async Task TimestampFormat_IsAppliedWithTheInvariantCulture()
    {
        // A culture with another calendar, so that using it would change the year.
        CultureInfo.CurrentCulture = new CultureInfo("th-TH");
        await using var fixture = new LoggingFixture(options => options.TimestampFormat = "yyyy");

        fixture.GetService<ILoggerFactory>()!.CreateLogger("Time").LogInformation("year");

        Assert.EndsWith($" :: {DateTime.Now.Year.ToString(CultureInfo.InvariantCulture)}", Line("year"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Q")]
    [InlineData("HH 'unterminated")]
    public async Task InvalidTimestampFormat_FailsWithAClearError(string format)
    {
        await using var fixture = new LoggingFixture(options => options.TimestampFormat = format);

        // Every time, so a later test cannot silently get a container with other settings.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var exception = Assert.Throws<ArgumentException>(() => fixture.GetServiceProvider());
            Assert.Equal(nameof(OutputLoggerOptions.TimestampFormat), exception.ParamName);
            Assert.Contains($"\"{format}\"", exception.Message);
        }
    }

    [Fact]
    public void UndefinedMinimumLevel_Throws()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new OutputLoggerOptions { MinimumLevel = (LogLevel)42 });

    [Fact]
    public async Task ChangingTheOptionsAfterTheContainerIsBuilt_HasNoEffect()
    {
        OutputLoggerOptions? captured = null;
        await using var fixture = new LoggingFixture(options => captured = options);
        var logger = fixture.GetService<ILoggerFactory>()!.CreateLogger("Frozen");

        captured!.MinimumLevel = LogLevel.None;
        logger.LogInformation("still written");

        Assert.Contains("still written", TestContext.Current.TestOutputHelper!.Output);
    }

    [Fact]
    public async Task Scopes_OfConcurrentFlows_DoNotMix()
    {
        await using var fixture = new LoggingFixture(options => options.IncludeScopes = true);
        var logger = fixture.GetService<ILoggerFactory>()!.CreateLogger("Flows");
        var cancellationToken = TestContext.Current.CancellationToken;

        await Task.WhenAll(Enumerable.Range(0, 20).Select(index => Task.Run(async () =>
        {
            using var scope = logger.BeginScope($"scope-{index}");
            await Task.Yield();
            logger.LogInformation("{Message}", $"message-{index};");
        }, cancellationToken)));

        for (var index = 0; index < 20; index++)
        {
            Assert.Contains($"Information - Category: Flows => scope-{index} : message-{index}; :: ", Line($"message-{index};"));
        }
    }

    /// <summary>A decorator that does not pass the external scope provider on still gets scopes.</summary>
    [Fact]
    public async Task Scopes_AreWritten_WhenTheBuiltInProviderIsWrapped()
    {
        await using var fixture = new WrappingFixture();
        var logger = fixture.GetService<ILoggerFactory>()!.CreateLogger("Wrapped");

        using (logger.BeginScope("outer"))
        {
            logger.LogInformation("inside");
        }
        logger.LogInformation("outside");

        Assert.Contains("Wrapped => outer : inside :: ", Line("inside"));
        Assert.Contains("Wrapped : outside :: ", Line("outside"));
    }

    /// <summary>
    /// The only thing that the output helper passed to a test class derived from <see cref="TestBedWithDI{TFixture}"/>
    /// changes about logging, if the class is the first to use the container.
    /// </summary>
    [Fact]
    public async Task OutputHelperOfTheTestClass_ReceivesOnlyWhatIsLoggedWhileNoTestIsRunning()
    {
        await using var fixture = new LoggingFixture();
        var helper = new RecordingOutputHelper();
        var logger = new Bed(helper, fixture).Get<ILoggerFactory>()!.CreateLogger("Fallback");

        logger.LogInformation("during the test");
        await OutsideAnyTest(() => logger.LogInformation("outside a test"));

        Assert.Contains("outside a test", Assert.Single(helper.Lines));
        Assert.Contains("during the test", TestContext.Current.TestOutputHelper!.Output);
    }

    private static Task OutsideAnyTest(Action action)
    {
        using (ExecutionContext.SuppressFlow())
        {
            return Task.Run(() =>
            {
                Assert.Null(TestContext.Current.Test);
                action();
            });
        }
    }

    private static string Line(string marker)
        => TestContext.Current.TestOutputHelper!.Output
            .Split(Environment.NewLine)
            .Single(line => line.Contains(marker));

    /// <summary>The timestamp has a resolution of one second, so it is one of two values.</summary>
    private static void AssertDefaultLine(Action log, Func<string> readLine, string prefix, string suffix = "")
    {
        var before = $"{DateTime.Now}";
        log();
        var after = $"{DateTime.Now}";

        Assert.Contains(readLine(), new[] { prefix + before + suffix, prefix + after + suffix });
    }

    private sealed class LoggingFixture(Action<OutputLoggerOptions>? configure = null, bool lowerContainerLevel = false)
        : TestBedFixture
    {
        protected override void AddServices(IServiceCollection services, IConfiguration configuration) { }

        protected override void ConfigureOutputLogger(OutputLoggerOptions options) => configure?.Invoke(options);

        protected override ILoggingBuilder AddLoggingProvider(ILoggingBuilder loggingBuilder, ILoggerProvider loggerProvider)
        {
            if (lowerContainerLevel)
            {
                loggingBuilder.SetMinimumLevel(LogLevel.Trace);
            }
            return base.AddLoggingProvider(loggingBuilder, loggerProvider);
        }
    }

    private sealed class Bed(ITestOutputHelper output, LoggingFixture fixture) : TestBedWithDI<LoggingFixture>(output, fixture)
    {
        public T? Get<T>() => GetService<T>();
    }

    private sealed class WrappingFixture : TestBedFixture
    {
        protected override void AddServices(IServiceCollection services, IConfiguration configuration) { }

        protected override void ConfigureOutputLogger(OutputLoggerOptions options) => options.IncludeScopes = true;

        protected override ILoggingBuilder AddLoggingProvider(ILoggingBuilder loggingBuilder, ILoggerProvider loggerProvider)
            => loggingBuilder.AddProvider(new Wrapper(loggerProvider));

        private sealed class Wrapper(ILoggerProvider inner) : ILoggerProvider
        {
            public ILogger CreateLogger(string categoryName) => inner.CreateLogger(categoryName);

            public void Dispose() => inner.Dispose();
        }
    }

    private sealed class RecordingOutputHelper : ITestOutputHelper
    {
        public List<string> Lines { get; } = [];

        public string Output => string.Join(Environment.NewLine, Lines);

        public void Write(string message) => Lines.Add(message);

        public void Write(string format, params object[] args) => Lines.Add(string.Format(format, args));

        public void WriteLine(string message) => Lines.Add(message);

        public void WriteLine(string format, params object[] args) => Lines.Add(string.Format(format, args));
    }
}

/// <summary>
/// A scope that one test never disposes must not show up in the next test of the class, which shares the
/// fixture and so the logger factory.
/// </summary>
public class OutputLoggerScopeLeakTests(ScopeLeakFixture fixture) : IClassFixture<ScopeLeakFixture>
{
    [Fact]
    public void FirstTest() => OpenAScopeAndLeaveIt("first");

    [Fact]
    public async Task SecondTest()
    {
        await Task.Yield();
        OpenAScopeAndLeaveIt("second");
    }

    [Fact]
    public void ThirdTest() => OpenAScopeAndLeaveIt("third");

    private void OpenAScopeAndLeaveIt(string name)
    {
        var logger = fixture.GetService<ILoggerFactory>()!.CreateLogger("Leak");

        logger.BeginScope($"left by {name}");
        logger.LogInformation("logged");

        Assert.Contains($"Category: Leak => left by {name} : logged", TestContext.Current.TestOutputHelper!.Output);
    }
}

public class ScopeLeakFixture : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration) { }

    protected override void ConfigureOutputLogger(OutputLoggerOptions options) => options.IncludeScopes = true;
}
