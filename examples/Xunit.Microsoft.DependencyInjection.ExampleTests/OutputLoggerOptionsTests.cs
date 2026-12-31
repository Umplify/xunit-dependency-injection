using Microsoft.Extensions.Logging;
using System;
using System.Globalization;
using System.Linq;

namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>
/// <see cref="TestBedFixture.ConfigureOutputLogger"/> controls what the built-in logger writes to the test output.
/// </summary>
public class OutputLoggerOptionsTests(ITestOutputHelper testOutputHelper, OutputLoggerOptionsFixture fixture)
    : TestBed<OutputLoggerOptionsFixture>(testOutputHelper, fixture)
{
    private ILogger Logger => _fixture.GetService<ILogger<OutputLoggerOptionsTests>>()!;

    [Fact]
    public void MessagesBelowTheMinimumLevelAreNotWritten()
    {
        var logger = Logger;

        logger.LogInformation("too quiet");
        logger.LogWarning("loud enough");

        Assert.False(logger.IsEnabled(LogLevel.Information));
        Assert.DoesNotContain("too quiet", _testOutputHelper.Output);
        Assert.Contains("loud enough", _testOutputHelper.Output);
    }

    [Fact]
    public void ActiveScopesAreWritten()
    {
        var logger = Logger;

        using (logger.BeginScope("order {OrderId}", 42))
        using (logger.BeginScope("payment"))
        {
            logger.LogWarning("declined");
        }
        logger.LogWarning("afterwards");

        Assert.Contains("Warning => order 42 => payment : declined :: ", _testOutputHelper.Output);
        Assert.Contains("Warning : afterwards :: ", _testOutputHelper.Output);
    }

    [Fact]
    public void TimestampsAreWrittenInUtc()
    {
        var before = DateTime.UtcNow.AddSeconds(-1);

        Logger.LogWarning("when");

        var line = _testOutputHelper.Output.Split('\n').Single(l => l.Contains(" : when :: "));
        var timestamp = line.Split(" :: ")[1].Trim();
        Assert.EndsWith("Z", timestamp);
        var parsed = DateTime.Parse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        Assert.InRange(parsed, before, DateTime.UtcNow.AddSeconds(1));
    }
}

/// <summary>Example showing how to see messages of the levels <c>Debug</c> and <c>Trace</c>.</summary>
public class TraceLoggingTests(TraceLoggingFixture fixture) : TestBed<TraceLoggingFixture>(fixture)
{
    [Fact]
    public void TraceMessagesAreWritten()
    {
        _fixture.GetService<ILogger<TraceLoggingTests>>()!.LogTrace("details");

        Assert.Contains("details", _testOutputHelper.Output);
    }
}
