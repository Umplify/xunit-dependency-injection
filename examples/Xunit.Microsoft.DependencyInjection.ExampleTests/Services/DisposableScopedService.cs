namespace Xunit.Microsoft.DependencyInjection.ExampleTests.Services;

/// <summary>
/// A scoped service that must not be used after disposal, as a <c>DbContext</c> would be.
/// </summary>
public sealed class DisposableScopedService : IDisposable
{
    public bool IsDisposed { get; private set; }

    public string Query()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        return "result";
    }

    public void Dispose() => IsDisposed = true;
}
