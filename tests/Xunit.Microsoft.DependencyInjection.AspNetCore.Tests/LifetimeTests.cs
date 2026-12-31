namespace Xunit.Microsoft.DependencyInjection.AspNetCore.Tests;

/// <summary>
/// The order in which the application starts and stops, and what remains when that fails. The <c>Program</c> of the
/// application runs at the same time as the fixture, and would stop and dispose the same host.
/// </summary>
public class LifetimeTests
{
    [Fact]
    public async Task Application_StopsBeforeAnythingItMayUseIsReleased()
    {
        await using var fixture = new ConfigurableFixture { Services = services => services.AddSingleton<Singleton>() };
        // Long enough for the Program to dispose the container, if it could.
        fixture.OnDisposeAsyncCore = () =>
        {
            Thread.Sleep(200);
            fixture.Events.Add($"can resolve: {fixture.GetService<Singleton>() is not null}");
        };
        await fixture.StartAsync();
        // xUnit.net does not know this fixture, so the scope lasts until the fixture is disposed.
        Assert.NotNull(fixture.GetScopedService<ScopedService>(TestContext.Current.TestOutputHelper!));
        Assert.NotNull(fixture.GetService<Singleton>());

        await fixture.DisposeAsync();

        // The Program and the fixture both stop the host, as with WebApplicationFactory alone.
        var events = fixture.Events.All.Where(text => text is not ("program ended" or "worker disposed")).Distinct();
        Assert.Equal(
            [
                "InitializeAsyncCore", "worker started", "worker stopped",
                "DisposeAsyncCore", "can resolve: True", "scoped service disposed", "singleton disposed",
            ],
            events);
        // Disposed when DisposeAsync returns, not at some time after it.
        Assert.Contains("worker disposed", fixture.Events.All);
    }

    [Fact]
    public async Task ProgramContinues_AfterTheFixtureIsDisposed()
    {
        var fixture = await new ConfigurableFixture().StartAsync();
        Assert.DoesNotContain("program ended", fixture.Events.All);

        await fixture.DisposeAsync();

        await WaitForAsync(fixture, "program ended");
    }

    [Fact]
    public async Task Dispose_ReleasesTheSameThings()
    {
        var fixture = await new ConfigurableFixture().StartAsync();
        var client = fixture.CreateClient();

        // What a caller does that only knows IDisposable.
        ((IDisposable)fixture).Dispose();

        Assert.Contains("worker stopped", fixture.Events.All);
        Assert.Contains("worker disposed", fixture.Events.All);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => client.GetAsync("/", TestContext.Current.CancellationToken));
    }

    /// <summary>For example in a UI test, whose only thread is blocked while the fixture is being disposed.</summary>
    [Fact]
    public async Task Dispose_DoesNotNeedTheThreadOfTheCaller()
    {
        var fixture = await new ConfigurableFixture { Services = services => services.AddSingleton<SlowSingleton>() }.StartAsync();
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
        Assert.Contains("slow singleton disposed", fixture.Events.All);
    }

    /// <summary>
    /// Many times, because the factory alone sometimes reports a disposed container instead: the Program can fail before
    /// the factory looks.
    /// </summary>
    [Theory]
    [InlineData("FailBeforeBuild", "No connection string.")]
    [InlineData("FailAfterBuild", "No connection string.")]
    [InlineData("FailInHostedService", "The port is taken.")]
    public async Task ApplicationFailsToStart_ErrorIsTheOriginalOne_AndNothingIsLeftRunning(string mode, string message)
    {
        for (var i = 0; i < 20; i++)
        {
            var fixture = new ConfigurableFixture { Mode = mode };

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.StartAsync());

            Assert.Equal(message, exception.Message);
            var events = fixture.Events.All;
            Assert.Equal(events.Count(text => text == "worker started"), events.Count(text => text == "worker disposed"));
            Assert.Throws<ObjectDisposedException>(() => fixture.GetServiceProvider());

            // xUnit.net disposes a fixture that failed to initialize.
            await fixture.DisposeAsync();
            Assert.Contains("DisposeAsyncCore", fixture.Events.All);
        }
    }

    [Theory]
    [InlineData("SwallowFailBeforeBuild", "without ever building an IHost")]
    [InlineData("SwallowFailAfterBuild", "If it catches exceptions, let it rethrow them")]
    [InlineData("SwallowFailInHostedService", "If it catches exceptions, let it rethrow them")]
    [InlineData("NeverRun", "has ended before the application started")]
    [InlineData("StopWithoutStart", "has ended before the application started")]
    public async Task ApplicationEndsWithoutAnException_IsAnErrorToo(string mode, string message)
    {
        await using var fixture = new ConfigurableFixture { Mode = mode };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.StartAsync());

        Assert.Contains(message, exception.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Swallow")]
    public async Task AddServicesFails_ErrorIsTheOriginalOne_EvenIfTheApplicationCatchesIt(string? mode)
    {
        await using var fixture = new ConfigurableFixture { Mode = mode, Services = _ => throw new InvalidOperationException("No fake for this.") };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.StartAsync());

        Assert.Equal("No fake for this.", (exception.InnerException ?? exception).Message);
        Assert.Contains("No fake for this.", exception.Message);
    }

    [Fact]
    public async Task HostedServiceFailsToStop_IsReported_AndEverythingElseIsStillReleased()
    {
        var fixture = await new ConfigurableFixture { Mode = "FailToStop", Services = services => services.AddSingleton<Singleton>() }.StartAsync();
        Assert.NotNull(fixture.GetService<Singleton>());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.DisposeAsync().AsTask());

        Assert.Equal("Cannot flush.", exception.Message);
        Assert.Contains("DisposeAsyncCore", fixture.Events.All);
        Assert.Contains("singleton disposed", fixture.Events.All);
    }

    /// <summary>The host stops the application then, and its Program would dispose the container under the running tests.</summary>
    [Fact]
    public async Task BackgroundServiceFails_ContainerStaysUsable_AndDisposalReportsIt()
    {
        var fixture = await new ConfigurableFixture().StartAsync();
        var lifetime = fixture.GetService<IHostApplicationLifetime>()!;
        fixture.GetService<IEnumerable<IHostedService>>()!.OfType<Worker>().Single().Fail("The queue is gone.");
        await UntilAsync(lifetime.ApplicationStopped);
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.NotNull(fixture.GetService<IGreeter>());
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.DisposeAsync().AsTask());

        Assert.Equal("The queue is gone.", exception.Message);
        Assert.Contains("worker disposed", fixture.Events.All);
    }

    /// <summary>
    /// The application stops while the factory is still busy with the start. Many times, because the outcome depends on
    /// which of them is faster.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BackgroundServiceFailsAtOnce_IsReported_AndTheContainerIsNotDisposedBefore(bool yields)
    {
        for (var i = 0; i < 100; i++)
        {
            var service = new FailsAtOnce(yields);
            var fixture = new ConfigurableFixture { Services = services => services.AddHostedService(_ => service) };
            var failures = new List<Exception?> { await Record.ExceptionAsync(() => fixture.StartAsync()) };
            if (failures[0] is null)
            {
                // It runs on the thread pool. On .NET 10, a service that is stopped before its turn comes never runs.
                await service.Running.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
                Assert.NotNull(fixture.GetService<IGreeter>());
            }
            failures.Add(await Record.ExceptionAsync(() => fixture.DisposeAsync().AsTask()));

            Assert.Equal("The queue does not exist.", Assert.Single(failures, failure => failure is not null)!.Message);
            Assert.Contains("worker disposed", fixture.Events.All);
        }
    }

    /// <summary>The factory would start the application a second time.</summary>
    [Fact]
    public async Task ClientDuringTheStart_FailsWithAClearError()
    {
        ConfigurableFixture? fixture = null;
        fixture = new ConfigurableFixture { Services = services => services.AddHostedService(_ => new RunsAtStart(() => fixture!.CreateClient())) };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fixture.StartAsync().WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));

        Assert.StartsWith("The application of ConfigurableFixture has not started yet.", exception.Message);
        await fixture.DisposeAsync();
    }

    /// <summary>The factory reads its list of clients while it disposes them.</summary>
    [Fact]
    public async Task ClientsCreatedDuringTheDisposal_AreRefusedOrDisposed()
    {
        for (var i = 0; i < 20; i++)
        {
            var fixture = await new ConfigurableFixture().StartAsync();
            var clients = Enumerable.Range(0, 1_000).Select(_ => fixture.CreateClient()).ToList();
            var creating = Task.Run(() =>
            {
                while (true)
                {
                    clients.Add(fixture.CreateClient());
                }
            }, TestContext.Current.CancellationToken);

            await fixture.DisposeAsync();

            await Assert.ThrowsAsync<ObjectDisposedException>(() => creating);
            Assert.All(clients, client => Assert.Throws<ObjectDisposedException>(() => client.Timeout = TimeSpan.FromSeconds(1)));
        }
    }

    [Fact]
    public async Task ApplicationStoppedByATest_IsNotStoppedAgain()
    {
        var fixture = await new ConfigurableFixture().StartAsync();
        var lifetime = fixture.GetService<IHostApplicationLifetime>()!;

        lifetime.StopApplication();
        await UntilAsync(lifetime.ApplicationStopped);
        await fixture.DisposeAsync();

        Assert.Single(fixture.Events.All, "worker stopped");
        await WaitForAsync(fixture, "program ended");
    }

    [Fact]
    public async Task HostStoppedByATest_DoesNotBlockTheTest()
    {
        await using var fixture = await new ConfigurableFixture().StartAsync();

        await fixture.GetService<IHost>()!.StopAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Clients_AreDisposedWithTheFixture_AndTheirRequestsAreAborted()
    {
        var fixture = await new ConfigurableFixture().StartAsync();
        var client = fixture.CreateClient();
        var request = client.GetAsync("/wait", CancellationToken.None);
        await WaitForAsync(fixture, "request started");

        await fixture.DisposeAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        await WaitForAsync(fixture, "request aborted");
        await Assert.ThrowsAsync<ObjectDisposedException>(() => client.GetAsync("/", TestContext.Current.CancellationToken));
        Assert.Throws<ObjectDisposedException>(() => fixture.CreateClient());
        Assert.Throws<ObjectDisposedException>(() => fixture.Server);
    }

    /// <summary>The factory keeps its clients in a list that is not made for this, so without a lock some get lost.</summary>
    [Fact]
    public async Task ClientsCreatedInParallel_AreAllDisposedWithTheFixture()
    {
        var fixture = await new ConfigurableFixture().StartAsync();
        var clients = new HttpClient[20_000];
        Parallel.For(0, clients.Length, i => clients[i] = fixture.CreateClient());

        await fixture.DisposeAsync();

        // A disposed client does not accept a new timeout.
        Assert.All(clients, client => Assert.Throws<ObjectDisposedException>(() => client.Timeout = TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public async Task UseBeforeInitialization_FailsWithAClearError()
    {
        await using var fixture = new ConfigurableFixture();

        Assert.StartsWith(
            "The application of ConfigurableFixture is not running. InitializeAsync starts it",
            Assert.Throws<InvalidOperationException>(() => fixture.CreateClient()).Message);
        Assert.Throws<InvalidOperationException>(() => fixture.Server);
        Assert.Throws<InvalidOperationException>(() => fixture.GetServiceProvider());
    }

    [Fact]
    public async Task SecondInitialization_FailsAndLeavesTheApplicationRunning()
    {
        await using var fixture = await new ConfigurableFixture().StartAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.StartAsync());

        Assert.Equal("Hello from the application", await fixture.GetAsync("/"));
    }

    [Fact]
    public async Task InitializationAfterDisposal_FailsBeforeItCreatesAnything()
    {
        var fixture = new ConfigurableFixture();
        await fixture.DisposeAsync();
        await fixture.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => fixture.StartAsync());

        Assert.DoesNotContain("InitializeAsyncCore", fixture.Events.All);
    }

    private static async Task WaitForAsync(ConfigurableFixture fixture, string text)
    {
        for (var i = 0; i < 500 && !fixture.Events.All.Contains(text); i++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
        Assert.Contains(text, fixture.Events.All);
    }

    private static Task UntilAsync(CancellationToken token)
        => Assert.ThrowsAnyAsync<OperationCanceledException>(() => Task.Delay(TimeSpan.FromSeconds(10), token));

    /// <summary>Runs nothing that is posted to it.</summary>
    private sealed class BlockedContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { }
    }

    private sealed class FailsAtOnce(bool yields) : BackgroundService
    {
        private readonly TaskCompletionSource _running = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Running => _running.Task;

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (yields)
            {
                await Task.Yield();
            }
            _running.SetResult();
            throw new InvalidOperationException("The queue does not exist.");
        }
    }

    private sealed class RunsAtStart(Action action) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            action();
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>Continues on the synchronization context of the caller, if there is one.</summary>
    private sealed class SlowSingleton(AppEvents events) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await Task.Delay(20);
            events.Add("slow singleton disposed");
        }
    }

    /// <summary>Like many services, it cannot be disposed synchronously.</summary>
    private sealed class Singleton(AppEvents events) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            events.Add("singleton disposed");
            return default;
        }
    }
}
