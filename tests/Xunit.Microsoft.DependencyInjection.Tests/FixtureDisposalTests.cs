namespace Xunit.Microsoft.DependencyInjection.Tests;

/// <summary>
/// <see cref="TestBedFixture"/> tracks synchronous and asynchronous disposal separately, so these tests
/// cover repeating either one and mixing the two.
/// </summary>
public class FixtureDisposalTests
{
    [Fact]
    public void Dispose_CalledTwice_DisposesContainerServicesOnce()
    {
        var fixture = new DisposalTrackingFixture();
        var service = fixture.GetService<DisposableService>()!;

        fixture.Dispose();
        fixture.Dispose();

        Assert.Equal(1, service.DisposeCount);
        Assert.Equal(0, fixture.DisposeAsyncCoreCount);
    }

    [Fact]
    public async Task DisposeAsync_CalledTwice_CleansUpOnce()
    {
        var fixture = new DisposalTrackingFixture();
        var service = fixture.GetService<AsyncDisposableService>()!;

        await fixture.DisposeAsync();
        await fixture.DisposeAsync();

        Assert.Equal(1, fixture.DisposeAsyncCoreCount);
        Assert.Equal(1, service.DisposeCount);
    }

    [Fact]
    public async Task Dispose_AfterDisposeAsync_DoesNothingMore()
    {
        var fixture = new DisposalTrackingFixture();
        // A service that is only IAsyncDisposable would make a synchronous container disposal throw.
        var service = fixture.GetService<AsyncDisposableService>()!;

        await fixture.DisposeAsync();
        fixture.Dispose();

        Assert.Equal(1, fixture.DisposeAsyncCoreCount);
        Assert.Equal(1, service.DisposeCount);
    }

    [Fact]
    public async Task DisposeAsync_AfterDispose_RunsAsyncCleanupButDoesNotDisposeServicesAgain()
    {
        var fixture = new DisposalTrackingFixture();
        var service = fixture.GetService<DisposableService>()!;

        fixture.Dispose();
        await fixture.DisposeAsync();
        await fixture.DisposeAsync();

        Assert.Equal(1, fixture.DisposeAsyncCoreCount);
        Assert.Equal(1, service.DisposeCount);
    }

    [Fact]
    public async Task DisposeAsync_WithoutABuiltContainer_RunsAsyncCleanupOnce()
    {
        var fixture = new DisposalTrackingFixture();

        await fixture.DisposeAsync();
        await fixture.DisposeAsync();

        Assert.Equal(1, fixture.DisposeAsyncCoreCount);
    }

    private sealed class DisposalTrackingFixture : TestBedFixture
    {
        public int DisposeAsyncCoreCount { get; private set; }

        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services
                .AddSingleton<DisposableService>()
                .AddSingleton<AsyncDisposableService>();

        protected override ValueTask DisposeAsyncCore()
        {
            DisposeAsyncCoreCount++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class DisposableService : IDisposable
    {
        public int DisposeCount { get; private set; }

        public void Dispose() => DisposeCount++;
    }

    private sealed class AsyncDisposableService : IAsyncDisposable
    {
        public int DisposeCount { get; private set; }

        public ValueTask DisposeAsync()
        {
            DisposeCount++;
            return ValueTask.CompletedTask;
        }
    }
}
