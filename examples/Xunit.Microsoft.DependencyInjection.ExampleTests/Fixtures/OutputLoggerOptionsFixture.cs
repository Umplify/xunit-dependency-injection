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
