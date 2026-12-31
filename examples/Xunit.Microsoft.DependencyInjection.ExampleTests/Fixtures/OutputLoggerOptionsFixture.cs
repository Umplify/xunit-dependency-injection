using Microsoft.Extensions.Logging;
using Xunit.Microsoft.DependencyInjection.Logging;

namespace Xunit.Microsoft.DependencyInjection.ExampleTests.Fixtures;

public class OutputLoggerOptionsFixture : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration) { }

    protected override void ConfigureOutputLogger(OutputLoggerOptions options)
    {
        options.MinimumLevel = LogLevel.Warning;
        options.IncludeScopes = true;
        options.IncludeCategory = false;
        options.UseUtcTimestamp = true;
        options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffK";
    }
}

/// <summary>Also lets messages below <c>Information</c> through, which the logging filters of the container hold back.</summary>
public class TraceLoggingFixture : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration) { }

    protected override ILoggingBuilder AddLoggingProvider(ILoggingBuilder loggingBuilder, ILoggerProvider loggerProvider)
        => base.AddLoggingProvider(loggingBuilder.SetMinimumLevel(LogLevel.Trace), loggerProvider);
}
