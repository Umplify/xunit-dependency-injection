using Microsoft.Extensions.Hosting;

namespace Xunit.Microsoft.DependencyInjection.Tests.Fixtures;

/// <summary>A host fixture that a test configures and that records what happens to it.</summary>
public class ConfigurableHostFixture : TestBedHostFixture
{
    public List<string> Events { get; } = [];

    public Action<IServiceCollection>? Services { get; init; }

    public Action<IHostApplicationBuilder>? Builder { get; init; }

    public Action<IConfigurationBuilder>? Secrets { get; init; }

    public Action? OnDisposeAsyncCore { get; set; }

    public string? Environment { get; init; }

    public ServiceProviderOptions? Options { get; init; }

    public TestAppSettings[] Files { get; init; } = [];

    /// <summary>Creates and initializes a fixture, as xUnit.net does.</summary>
    public static async Task<ConfigurableHostFixture> StartAsync(Action<IServiceCollection>? services = null)
        => await new ConfigurableHostFixture { Services = services }.StartAsync();

    public async Task<ConfigurableHostFixture> StartAsync()
    {
        await InitializeAsync();
        return this;
    }

    protected override string EnvironmentName => Environment ?? base.EnvironmentName;

    protected override ValueTask InitializeAsyncCore()
    {
        Events.Add("InitializeAsyncCore");
        return default;
    }

    protected override void ConfigureHost(IHostApplicationBuilder builder) => Builder?.Invoke(builder);

    protected override void AddServices(IServiceCollection services, IConfiguration configuration) => Services?.Invoke(services);

    protected override IEnumerable<TestAppSettings> GetTestAppSettings() => Files;

    protected override void AddUserSecrets(IConfigurationBuilder configurationBuilder) => Secrets?.Invoke(configurationBuilder);

    protected override ServiceProviderOptions? GetServiceProviderOptions() => Options ?? base.GetServiceProviderOptions();

    protected override ValueTask DisposeAsyncCore()
    {
        Events.Add("DisposeAsyncCore");
        OnDisposeAsyncCore?.Invoke();
        return default;
    }
}

/// <summary>Records its lifetime, and can fail.</summary>
public sealed class RecordingHostedService(
    string name, List<string> events, Exception? startFailure = null, Exception? stopFailure = null) : IHostedService, IDisposable
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        events.Add($"{name} started");
        return startFailure is null ? Task.CompletedTask : Task.FromException(startFailure);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        events.Add($"{name} stopped");
        return stopFailure is null ? Task.CompletedTask : Task.FromException(stopFailure);
    }

    public void Dispose() => events.Add($"{name} disposed");
}

/// <summary>Runs a delegate as a background service.</summary>
public sealed class DelegateBackgroundService(Func<CancellationToken, Task> execute) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => execute(stoppingToken);
}

public sealed class RecordingDisposable(string name, List<string> events) : IAsyncDisposable
{
    public ValueTask DisposeAsync()
    {
        events.Add($"{name} disposed");
        return default;
    }
}
