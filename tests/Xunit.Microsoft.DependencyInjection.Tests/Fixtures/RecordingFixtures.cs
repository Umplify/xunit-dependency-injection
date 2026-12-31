using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Tests.Fixtures;

/// <summary>A scoped service that records its lifetime in the <see cref="InnerTestRun"/> it is created in.</summary>
public sealed class RecordedService : IAsyncDisposable
{
    private readonly InnerTestRun _run = InnerTestRun.Current;
    private readonly int _number;
    private int _claimed;

    public RecordedService()
    {
        _number = _run.NextServiceNumber();
        _run.Record($"service {_number} created");
    }

    public bool IsDisposed { get; private set; }

    public void Use(string user) => _run.Record($"{user} uses {(IsDisposed ? "disposed " : "")}service {_number}");

    /// <summary>Returns <see langword="true"/> to the first caller only.</summary>
    public bool TryClaim() => Interlocked.Exchange(ref _claimed, 1) == 0;

    public async ValueTask DisposeAsync()
    {
        await Task.Yield();
        IsDisposed = true;
        _run.Record($"service {_number} released");
    }
}

/// <summary>Lets two tests wait for each other.</summary>
public sealed class Rendezvous
{
    private readonly TaskCompletionSource _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _arrived;

    /// <summary>Returns <see langword="true"/> to the second one to arrive.</summary>
    public async Task<bool> SignalAndWaitAsync()
    {
        var isSecond = Interlocked.Increment(ref _arrived) == 2;
        if (isSecond)
        {
            _bothArrived.SetResult();
        }
        await _bothArrived.Task.WaitAsync(TimeSpan.FromSeconds(10));
        return isSecond;
    }
}

/// <summary>For use in an <see cref="InnerTestRun"/>.</summary>
public abstract class RecordingFixture : TestBedFixture
{
    public Rendezvous BothTestsAreRunning { get; } = new();

    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services
            .AddScoped<RecordedService>()
            .AddKeyedScoped("same", (provider, _) => provider.GetRequiredService<RecordedService>())
            .AddScoped<ThrowingOnDisposeService>();

    /// <summary>Runs before the fixture releases the scopes it still has.</summary>
    protected override ValueTask DisposeAsyncCore()
    {
        InnerTestRun.Current.Record("fixture disposed");
        return default;
    }
}

/// <summary>Leaves <see cref="TestBedFixture.UsePerTestScope"/> alone, so that these tests also pin its default.</summary>
public class ScopeOffFixture : RecordingFixture;

/// <summary>Replaces the notification that <see cref="TestBedFixture"/> relies on.</summary>
public class ScopeOffHookFixture : RecordingFixture, INotifyTestLifecycleAsync
{
    public ValueTask OnTestStartingAsync(IXunitTest test) => default;

    public ValueTask OnTestFinishedAsync(IXunitTest test) => default;
}

/// <summary>Replaces only half of the interface; <see cref="TestBedFixture"/> still hears that a test finished.</summary>
public class ScopeOffStartHookFixture : RecordingFixture, INotifyTestLifecycleAsync
{
    public ValueTask OnTestStartingAsync(IXunitTest test) => default;
}

public class ScopeOnFixture : RecordingFixture
{
    protected override bool UsePerTestScope => true;
}

/// <summary>Replaces the notification that <see cref="TestBedFixture"/> relies on.</summary>
public class ScopeOnHookFixture : ScopeOffHookFixture
{
    protected override bool UsePerTestScope => true;
}
