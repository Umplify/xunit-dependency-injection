namespace Xunit.Microsoft.DependencyInjection.AspNetCore.Tests;

/// <summary>A fixture that a test configures. <see cref="Events"/> records what happens to it and to the application.</summary>
public class ConfigurableFixture : TestBedWebApplicationFixture<Program>
{
    public AppEvents Events { get; } = new();

    /// <summary>What the application should do wrong, see its Program.cs.</summary>
    public string? Mode { get; init; }

    public Action<IServiceCollection>? Services { get; init; }

    public Action<IWebHostBuilder>? WebHost { get; init; }

    public Action<IConfigurationBuilder>? Secrets { get; init; }

    public string? Environment { get; init; }

    public ServiceProviderOptions? Options { get; init; }

    public TestAppSettings[] Files { get; init; } = [];

    public Action? OnDisposeAsyncCore { get; set; }

    /// <summary>Initializes the fixture, as xUnit.net does.</summary>
    public async Task<ConfigurableFixture> StartAsync()
    {
        await InitializeAsync();
        return this;
    }

    public Task<string> GetAsync(string path) => CreateClient().GetStringAsync(path, TestContext.Current.CancellationToken);

    protected override string EnvironmentName => Environment ?? base.EnvironmentName;

    protected override ValueTask InitializeAsyncCore()
    {
        Events.Add("InitializeAsyncCore");
        return default;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        if (Mode is not null)
        {
            builder.UseSetting("Mode", Mode);
        }
        WebHost?.Invoke(builder);
    }

    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(Events);
        Services?.Invoke(services);
    }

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

public sealed class FakeGreeter(string greeting = "Hello from the test") : IGreeter
{
    public string Greet() => greeting;
}
