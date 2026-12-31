using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using MinimalApiTestApp;

// Tests choose what goes wrong with this setting, which the factory passes as an argument.
var mode = new ConfigurationBuilder().AddCommandLine(args).Build()["Mode"];
try
{
    var builder = mode == "IgnoreArguments" ? WebApplication.CreateBuilder() : WebApplication.CreateBuilder(args);

    Fail("FailBeforeBuild");
    builder.Services.AddSingleton<IGreeter, Greeter>();
    builder.Services.AddSingleton(new EarlySetting(builder.Configuration["Setting"]));
    builder.Services.AddSingleton<ILoggerProvider>(NullLoggerProvider.Instance);
    builder.Services.AddScoped<ScopedService>();
    builder.Services.AddHostedService<Worker>();
    // Tests replace it to see what happens.
    builder.Services.TryAddSingleton<AppEvents>();
    if (mode == "OtherContainer")
    {
        builder.Host.UseServiceProviderFactory(new OtherContainerFactory());
    }

    await using var app = builder.Build();
    Fail("FailAfterBuild");
    var events = app.Services.GetRequiredService<AppEvents>();

    app.MapGet("/", (IGreeter greeter) => greeter.Greet());
    app.MapGet("/environment", (IWebHostEnvironment environment) => new[] { environment.EnvironmentName, environment.ApplicationName, environment.ContentRootPath });
    app.MapGet("/settings/{key}", (string key, IConfiguration configuration) => configuration[key]);
    app.MapGet("/early", (EarlySetting setting) => setting.Value);
    app.MapGet("/scoped", (ScopedService service) => service.Id);
    app.MapGet("/log/{message}", async (string message, ILogger<AppEvents> logger) =>
    {
        logger.LogInformation("{Message} before", message);
        await Task.Delay(20);
        logger.LogInformation("{Message} after", message);
    });
    app.MapGet("/wait", async (CancellationToken aborted) =>
    {
        events.Add("request started");
        try
        {
            await Task.Delay(Timeout.Infinite, aborted);
        }
        finally
        {
            events.Add("request aborted");
        }
    });

    if (mode == "StopWithoutStart")
    {
        await app.StopAsync();
        return;
    }
    if (mode != "NeverRun")
    {
        await app.RunAsync();
    }
    events.Add("program ended");
}
catch when (mode?.StartsWith("Swallow") == true)
{
}

void Fail(string when)
{
    if (mode == when || mode == "Swallow" + when)
    {
        throw new InvalidOperationException("No connection string.");
    }
}
