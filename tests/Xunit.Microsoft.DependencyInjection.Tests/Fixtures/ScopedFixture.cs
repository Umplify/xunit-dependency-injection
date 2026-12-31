using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Tests.Fixtures;

public sealed class DisposableService : IDisposable
{
    public int DisposeCount { get; private set; }

    public void Dispose() => DisposeCount++;
}

/// <summary>Disposing its scope synchronously would throw.</summary>
public sealed class AsyncOnlyDisposableService : IAsyncDisposable
{
    public int DisposeCount { get; private set; }

    public async ValueTask DisposeAsync()
    {
        await Task.Yield();
        DisposeCount++;
    }
}

public sealed class ThrowingOnDisposeService : IDisposable
{
    public const string Message = "Disposal failed.";

    public void Dispose() => throw new InvalidOperationException(Message);
}

public sealed class DisposableSingleton : IDisposable
{
    public bool IsDisposed { get; private set; }

    public void Dispose() => IsDisposed = true;
}

public sealed class ServiceUsingASingletonOnDispose(DisposableSingleton singleton) : IDisposable
{
    public bool? SingletonWasDisposedFirst { get; private set; }

    public void Dispose() => SingletonWasDisposedFirst = singleton.IsDisposed;
}

public class ScopedFixture : TestBedFixture
{
    /// <summary>The services handed out during a test run, for later tests to inspect.</summary>
    public List<DisposableService> Resolved { get; } = [];

    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services
            .AddSingleton<DisposableSingleton>()
            .AddScoped<DisposableService>()
            .AddScoped<AsyncOnlyDisposableService>()
            .AddScoped<ThrowingOnDisposeService>()
            .AddScoped<ServiceUsingASingletonOnDispose>();
}

/// <summary>Hooks the class lifecycle, as <c>LifecycleAwareFixture</c> in the examples does.</summary>
public class ClassHookFixture : ScopedFixture, INotifyTestClassLifecycleAsync
{
    public List<string> StartedClasses { get; } = [];

    public ValueTask OnTestClassStartingAsync(IXunitTestClass testClass)
    {
        StartedClasses.Add(testClass.TestClassSimpleName);
        return default;
    }

    public ValueTask OnTestClassFinishedAsync(IXunitTestClass testClass) => default;
}

/// <summary>Hooks each test through the synchronous interface.</summary>
public class SyncTestHookFixture : ScopedFixture, INotifyTestLifecycle
{
    public List<string> FinishedTests { get; } = [];

    public void OnTestStarting(IXunitTest test) { }

    public void OnTestFinished(IXunitTest test) => FinishedTests.Add(test.UniqueID);
}

/// <summary>Hooks each test through the interface <see cref="TestBedFixture"/> itself relies on.</summary>
public class AsyncTestHookFixture : ScopedFixture, INotifyTestLifecycleAsync
{
    public List<string> FinishedTests { get; } = [];

    public ValueTask OnTestStartingAsync(IXunitTest test) => default;

    public ValueTask OnTestFinishedAsync(IXunitTest test)
    {
        FinishedTests.Add(test.UniqueID);
        return default;
    }
}
