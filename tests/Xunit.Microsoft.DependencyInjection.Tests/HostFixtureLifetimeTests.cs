using Microsoft.Extensions.Hosting;

namespace Xunit.Microsoft.DependencyInjection.Tests;

/// <summary>
/// The order in which a <see cref="TestBedHostFixture"/> starts and stops its parts, and what remains when that fails.
/// </summary>
public class HostFixtureLifetimeTests
{
    [Fact]
    public async Task HostedServices_StopBeforeAnythingTheyMayUseIsReleased()
    {
        List<string> events = null!;
        var fixture = new ConfigurableHostFixture
        {
            Services = services => services
                .AddSingleton(_ => new RecordingDisposable("singleton", events))
                .AddKeyedScoped("scoped", (_, _) => new RecordingDisposable("scoped", events))
                .AddSingleton<IHostedService>(_ => new RecordingHostedService("first", events))
                .AddSingleton<IHostedService>(_ => new RecordingHostedService("second", events)),
        };
        events = fixture.Events;
        fixture.OnDisposeAsyncCore = () => events.Add($"can resolve: {fixture.GetService<RecordingDisposable>() is not null}");

        await fixture.InitializeAsync();
        // xUnit.net does not know this fixture, so the scope lasts until the fixture is disposed.
        var scope = fixture.GetScopedService<IServiceProvider>(TestContext.Current.TestOutputHelper!)!;
        Assert.NotNull(scope.GetKeyedService<RecordingDisposable>("scoped"));
        await fixture.DisposeAsync();

        Assert.Equal(
            [
                "InitializeAsyncCore", "first started", "second started",
                "second stopped", "first stopped", "DisposeAsyncCore", "can resolve: True", "scoped disposed",
            ],
            events.Take(8));
        Assert.Equal(["first disposed", "second disposed", "singleton disposed"], events.Skip(8).Order());
    }

    [Fact]
    public async Task Dispose_StopsTheHostToo()
    {
        var events = new List<string>();
        var fixture = await ConfigurableHostFixture.StartAsync(services => services
            .AddSingleton<IHostedService>(_ => new RecordingHostedService("service", events)));

        // What a caller does that only knows IDisposable.
        ((IDisposable)fixture).Dispose();

        Assert.Equal(["service started", "service stopped", "service disposed"], events);
        Assert.Throws<ObjectDisposedException>(() => fixture.Host);
    }

    /// <summary>For example in a UI test, whose only thread is blocked while the fixture is being disposed.</summary>
    [Fact]
    public async Task Dispose_DoesNotNeedTheThreadOfTheCaller()
    {
        var fixture = await ConfigurableHostFixture.StartAsync(services => services
            .AddSingleton<SlowSingleton>()
            .AddHostedService(_ => new DelegateBackgroundService(token => Task.Delay(Timeout.Infinite, token))));
        Assert.NotNull(fixture.GetService<SlowSingleton>());
        var disposed = new TaskCompletionSource();
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new BlockedContext());
            fixture.Dispose();
            disposed.SetResult();
        })
        { IsBackground = true };

        thread.Start();

        await disposed.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task HostDisposedByATest_DoesNotFailTheFixture()
    {
        var fixture = await ConfigurableHostFixture.StartAsync();

        fixture.Host.Dispose();
        await fixture.DisposeAsync();

        Assert.Contains("DisposeAsyncCore", fixture.Events);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HostAfterItWasReleased_SaysThatTheFixtureIsDisposed(bool synchronously)
    {
        var fixture = new UsesTheHostAfterwardsFixture();
        await fixture.InitializeAsync();

        if (synchronously)
        {
            ((IDisposable)fixture).Dispose();
        }
        else
        {
            await fixture.DisposeAsync();
        }

        Assert.IsType<ObjectDisposedException>(fixture.Error);
    }

    [Fact]
    public async Task InitializationAfterDisposal_FailsBeforeItCreatesAnything()
    {
        var fixture = new ConfigurableHostFixture();
        await fixture.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => fixture.InitializeAsync().AsTask());

        Assert.DoesNotContain("InitializeAsyncCore", fixture.Events);
    }

    [Fact]
    public async Task DisposeAsync_CalledTwice_StopsOnce()
    {
        var events = new List<string>();
        var fixture = await ConfigurableHostFixture.StartAsync(services => services
            .AddSingleton<IHostedService>(_ => new RecordingHostedService("service", events)));

        await fixture.DisposeAsync();
        await fixture.DisposeAsync();
        fixture.Dispose();

        Assert.Equal(["service started", "service stopped", "service disposed"], events);
    }

    [Fact]
    public async Task HostStoppedByATest_IsNotStoppedAgain()
    {
        var events = new List<string>();
        var fixture = await ConfigurableHostFixture.StartAsync(services => services
            .AddSingleton<IHostedService>(_ => new RecordingHostedService("service", events)));

        await fixture.Host.StopAsync(TestContext.Current.CancellationToken);
        await fixture.DisposeAsync();

        Assert.Equal(["service started", "service stopped", "service disposed"], events);
    }

    [Fact]
    public async Task HostedServiceFailsToStart_NothingIsLeftRunning()
    {
        var events = new List<string>();
        var failure = new InvalidOperationException("The port is taken.");
        var fixture = new ConfigurableHostFixture
        {
            Services = services => services
                .AddSingleton<IHostedService>(_ => new RecordingHostedService("first", events))
                .AddSingleton<IHostedService>(_ => new RecordingHostedService("second", events, failure, stopFailure: new("Never started.")))
                .AddSingleton<IHostedService>(_ => new RecordingHostedService("third", events, stopFailure: new("Never started."))),
        };

        // The exception itself, not one that also reports the services that could not be stopped.
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.InitializeAsync().AsTask()));

        Assert.DoesNotContain("third started", events);
        Assert.Contains("first stopped", events);
        Assert.Equal(["first disposed", "second disposed", "third disposed"], events.TakeLast(3).Order());

        // xUnit.net disposes a fixture that failed to initialize.
        events.Clear();
        await fixture.DisposeAsync();
        Assert.Empty(events);
        Assert.Contains("DisposeAsyncCore", fixture.Events);
    }

    [Fact]
    public async Task HostedServiceCannotBeCreated_ErrorIsTheOriginalOne()
    {
        var events = new List<string>();
        var fixture = new ConfigurableHostFixture
        {
            Services = services => services
                .AddSingleton<IHostedService>(_ => new RecordingHostedService("first", events))
                .AddSingleton<IHostedService>(_ => throw new InvalidOperationException("No connection string.")),
        };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.InitializeAsync().AsTask());

        Assert.Equal("No connection string.", exception.Message);
        Assert.Equal(["first disposed"], events);
        await fixture.DisposeAsync();
    }

    [Fact]
    public async Task HostedServiceFailsToStop_EverythingElseIsStillReleased()
    {
        var events = new List<string>();
        var fixture = await ConfigurableHostFixture.StartAsync(services => services
            .AddSingleton<IHostedService>(_ => new RecordingHostedService("first", events))
            .AddSingleton<IHostedService>(_ => new RecordingHostedService("second", events, stopFailure: new InvalidOperationException("Cannot flush."))));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.DisposeAsync().AsTask());

        Assert.Equal("Cannot flush.", exception.Message);
        Assert.Equal(["second stopped", "first stopped"], events.Skip(2).Take(2));
        Assert.Equal(["first disposed", "second disposed"], events.Skip(4).Order());
        Assert.Contains("DisposeAsyncCore", fixture.Events);
        Assert.Throws<ObjectDisposedException>(() => fixture.GetServiceProvider());
    }

    /// <summary>The host waits for the service itself here, and gives up on it.</summary>
    [Fact]
    public async Task BackgroundServiceIgnoresTheStoppingToken_DisposalContinuesAfterTheShutdownTimeout()
    {
        var never = new TaskCompletionSource();
        var fixture = await ConfigurableHostFixture.StartAsync(services => services
            .Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromMilliseconds(100))
            .AddHostedService(_ => new DelegateBackgroundService(_ => never.Task)));

        await fixture.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
    }

    /// <summary>The host would wait for this one forever.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HostedServiceIgnoresTheCancellationOfItsStop_FailsInsteadOfHanging(bool blocksTheThread)
    {
        using var release = new ManualResetEventSlim();
        var events = new List<string>();
        var fixture = await ConfigurableHostFixture.StartAsync(services => services
            .Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromMilliseconds(100))
            .AddSingleton(_ => new RecordingDisposable("singleton", events))
            .AddHostedService(_ => new NeverStops(blocksTheThread ? release : null)));
        Assert.NotNull(fixture.GetService<RecordingDisposable>());

        var exception = await Assert.ThrowsAsync<TimeoutException>(() => fixture.DisposeAsync().AsTask());
        release.Set();

        Assert.StartsWith($"The host of {nameof(ConfigurableHostFixture)} did not stop.", exception.Message);
        Assert.Equal(["singleton disposed"], events);
    }

    /// <summary>
    /// The exception is not lost, although no test output shows what the host logs. .NET 11 reports it from the host.
    /// </summary>
    [Fact]
    public async Task BackgroundServiceFails_DisposalReportsIt()
    {
        var failed = new TaskCompletionSource();
        var fixture = await ConfigurableHostFixture.StartAsync(services => services
            .AddHostedService(_ => new DelegateBackgroundService(async _ =>
            {
                await failed.Task;
                throw new InvalidOperationException("The queue is gone.");
            })));
        var stopping = fixture.GetService<IHostApplicationLifetime>()!.ApplicationStopping;
        failed.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Task.Delay(TimeSpan.FromSeconds(10), stopping));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.DisposeAsync().AsTask());

        Assert.Equal("The queue is gone.", exception.Message);
    }

    [Fact]
    public async Task BackgroundServiceFails_AndTheHostIgnoresIt_DisposalDoesToo()
    {
        var fixture = await ConfigurableHostFixture.StartAsync(services => services
            .Configure<HostOptions>(options => options.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore)
            .AddHostedService(_ => new DelegateBackgroundService(_ => throw new InvalidOperationException("Expected."))));
        var service = Assert.IsType<DelegateBackgroundService>(Assert.Single(fixture.GetService<IEnumerable<IHostedService>>()!));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ExecuteTask!);

        await fixture.DisposeAsync();
    }

    [Fact]
    public async Task UseBeforeInitialization_FailsWithAClearError()
    {
        var fixture = new ConfigurableHostFixture();

        var exception = Assert.Throws<InvalidOperationException>(() => fixture.GetServiceProvider());
        Assert.StartsWith($"The host of {nameof(ConfigurableHostFixture)} is not running. InitializeAsync builds and starts it", exception.Message);
        Assert.Throws<InvalidOperationException>(() => fixture.Host);

        await fixture.StartAsync();
        Assert.NotNull(fixture.GetServiceProvider());
        Assert.Same(fixture.Host, fixture.GetService<IHost>());
        Assert.Same(fixture.Host.Services, fixture.GetServiceProvider());
        await fixture.DisposeAsync();
        Assert.Throws<ObjectDisposedException>(() => fixture.Host);
    }

    [Fact]
    public async Task SecondInitialization_FailsAndLeavesTheHostRunning()
    {
        await using var fixture = await ConfigurableHostFixture.StartAsync();
        var host = fixture.Host;

        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.InitializeAsync().AsTask());

        Assert.Same(host, fixture.Host);
        Assert.False(host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.IsCancellationRequested);
    }

    /// <summary>Runs nothing that is posted to it.</summary>
    private sealed class BlockedContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { }
    }

    /// <summary>Continues on the synchronization context of the caller, if there is one.</summary>
    private sealed class SlowSingleton : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await Task.Delay(20);
    }

    private sealed class UsesTheHostAfterwardsFixture : TestBedHostFixture
    {
        public Exception? Error { get; private set; }

        protected override void AddServices(IServiceCollection services, IConfiguration configuration) { }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            Error ??= Record.Exception(() => Host);
        }
    }

    private sealed class NeverStops(ManualResetEventSlim? blockUntil) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken)
        {
            blockUntil?.Wait(CancellationToken.None);
            return new TaskCompletionSource().Task;
        }
    }
}
