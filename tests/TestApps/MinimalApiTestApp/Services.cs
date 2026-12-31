using System.Collections.Concurrent;

namespace MinimalApiTestApp;

public interface IGreeter
{
    string Greet();
}

public sealed class Greeter : IGreeter
{
    public string Greet() => "Hello from the application";
}

/// <summary>What the application read from the configuration before it built its host.</summary>
public sealed record EarlySetting(string? Value);

public sealed class ScopedService(AppEvents events) : IDisposable
{
    public Guid Id { get; } = Guid.NewGuid();

    public void Dispose() => events.Add("scoped service disposed");
}

/// <summary>What has happened in the application, in order.</summary>
public sealed class AppEvents
{
    private readonly ConcurrentQueue<string> _events = [];

    public string[] All => [.. _events];

    public void Add(string text) => _events.Enqueue(text);
}

/// <summary>Records when it runs, and does what a test asks for.</summary>
public sealed class Worker(AppEvents events, IConfiguration configuration) : BackgroundService
{
    private readonly TaskCompletionSource _failure = new();

    public void Fail(string message) => _failure.SetException(new InvalidOperationException(message));

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        events.Add("worker started");
        return configuration["Mode"]?.EndsWith("FailInHostedService") == true
            ? throw new InvalidOperationException("The port is taken.")
            : base.StartAsync(cancellationToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        events.Add("worker stopped");
        await base.StopAsync(cancellationToken);
        if (configuration["Mode"] == "FailToStop")
        {
            throw new InvalidOperationException("Cannot flush.");
        }
    }

    public override void Dispose()
    {
        events.Add("worker disposed");
        base.Dispose();
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => _failure.Task.WaitAsync(stoppingToken);
}

/// <summary>Stands for a container such as Autofac.</summary>
public sealed class OtherContainerFactory : IServiceProviderFactory<IServiceCollection>
{
    public IServiceCollection CreateBuilder(IServiceCollection services) => services;

    public IServiceProvider CreateServiceProvider(IServiceCollection containerBuilder) => new OtherContainer(containerBuilder.BuildServiceProvider());

    private sealed class OtherContainer(ServiceProvider inner) : IServiceProvider, IDisposable
    {
        public object? GetService(Type serviceType) => inner.GetService(serviceType);

        public void Dispose() => inner.Dispose();
    }
}
