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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UseAfterDisposeAsync_Throws(bool containerWasBuilt)
    {
        var fixture = new DisposalTrackingFixture();
        if (containerWasBuilt)
        {
            Assert.NotNull(fixture.GetService<DisposableService>());
        }

        await fixture.DisposeAsync();

        AssertUnusable(fixture);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UseAfterDispose_Throws(bool containerWasBuilt)
    {
        var fixture = new DisposalTrackingFixture();
        if (containerWasBuilt)
        {
            Assert.NotNull(fixture.GetService<DisposableService>());
        }

        fixture.Dispose();

        AssertUnusable(fixture);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DisposeAsyncCore_CanStillResolveServices(bool containerWasBuilt)
    {
        var fixture = new ResolvesDuringCleanupFixture();
        if (containerWasBuilt)
        {
            Assert.NotNull(fixture.GetService<DisposableService>());
        }

        await fixture.DisposeAsync();

        Assert.NotNull(fixture.ResolvedDuringCleanup);
        Assert.Equal(1, fixture.ResolvedDuringCleanup.DisposeCount);
    }

    private static void AssertUnusable(TestBedFixture fixture)
    {
        var exception = Assert.Throws<ObjectDisposedException>(() => fixture.GetService<DisposableService>());
        Assert.Contains(nameof(DisposalTrackingFixture), exception.ObjectName);
        Assert.Throws<ObjectDisposedException>(() => fixture.GetScopedService<DisposableService>(TestContext.Current.TestOutputHelper!));
        Assert.Throws<ObjectDisposedException>(() => fixture.GetScopedService<DisposableService>());
        Assert.Throws<ObjectDisposedException>(() => fixture.GetAsyncScope());
    }

    private sealed class ResolvesDuringCleanupFixture : TestBedFixture
    {
        public DisposableService? ResolvedDuringCleanup { get; private set; }

        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services.AddSingleton<DisposableService>();

        protected override ValueTask DisposeAsyncCore()
        {
            ResolvedDuringCleanup = GetService<DisposableService>();
            return ValueTask.CompletedTask;
        }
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
