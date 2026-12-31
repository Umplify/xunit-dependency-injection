using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Tests;

/// <summary>
/// What <see cref="TestBedFixture.UsePerTestScope"/> changes about where services are resolved from, and what it
/// leaves alone. <see cref="PerTestScopeInATestRunTests"/> covers the lifetime of the scope in a real run.
/// </summary>
public class PerTestScopeTests(ITestOutputHelper testOutputHelper)
{
    private const string Key = "key";

    /// <summary>Every way in which a test class resolves a service without asking for a new scope.</summary>
    private static readonly Dictionary<string, (string? Key, Func<Bed, DisposableService?> Resolve)> _resolvers = new()
    {
        ["[Inject]"] = (null, bed => bed.Injected),
        ["[Inject(Required = true)]"] = (null, bed => bed.InjectedRequired),
        ["[Inject(key)]"] = (Key, bed => bed.InjectedKeyed),
        ["GetService<T>()"] = (null, bed => bed.Get<DisposableService>()),
        ["GetKeyedService<T>(key)"] = (Key, bed => bed.GetKeyed<DisposableService>(Key)),
        ["ResolveService(type)"] = (null, bed => (DisposableService?)bed.Resolve(typeof(DisposableService))),
        ["ResolveService(type, key)"] = (Key, bed => (DisposableService?)bed.Resolve(typeof(DisposableService), Key)),
    };

    public static TheoryData<string> Resolvers => [.. _resolvers.Keys];

    [Theory]
    [MemberData(nameof(Resolvers))]
    public async Task SwitchOff_TestClassResolvesFromTheRoot(string resolver)
    {
        await using var fixture = new SwitchFixture(usePerTestScope: false);
        var (key, resolve) = _resolvers[resolver];

        Assert.Same(FromRoot(fixture, key), resolve(CreateBed(fixture)));
    }

    [Theory]
    [MemberData(nameof(Resolvers))]
    public async Task SwitchOn_TestClassResolvesFromTheScopeOfTheTest(string resolver)
    {
        await using var fixture = new SwitchFixture(usePerTestScope: true);
        var (key, resolve) = _resolvers[resolver];

        var service = resolve(CreateBed(fixture))!;

        Assert.NotSame(FromRoot(fixture, key), service);
        // Every other way gives the same instance, even through another object created for the same test.
        var other = CreateBed(fixture);
        Assert.All(_resolvers.Values.Where(r => r.Key == key), r => Assert.Same(service, r.Resolve(other)));

        await FinishTestAsync(fixture);
        Assert.Equal(1, service.DisposeCount);
        Assert.Equal(0, FromRoot(fixture, key).DisposeCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetScopedService_KeepsCreatingAScopeForEachCall(bool usePerTestScope)
    {
        await using var fixture = new SwitchFixture(usePerTestScope);
        var bed = CreateBed(fixture);

        DisposableService[] services = [bed.Injected!, FromRoot(fixture), bed.GetScoped<DisposableService>()!, bed.GetScoped<DisposableService>()!];

        Assert.Equal(usePerTestScope ? 4 : 3, services.Distinct().Count());
        await FinishTestAsync(fixture);
        Assert.All(services[2..], service => Assert.Equal(1, service.DisposeCount));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MethodsOfTheFixture_AreNotAffected(bool usePerTestScope)
    {
        await using var fixture = new SwitchFixture(usePerTestScope);
        var injected = CreateBed(fixture).Injected;
        var root = fixture.GetServiceProvider(testOutputHelper);
        var fromRoot = root.GetRequiredService<DisposableService>();
        var keyedFromRoot = root.GetRequiredKeyedService<DisposableService>(Key);

        Assert.Same(root, fixture.GetServiceProvider());
        Assert.Same(fromRoot, fixture.GetService<DisposableService>());
        Assert.Same(fromRoot, fixture.GetService<DisposableService>(testOutputHelper));
        Assert.Same(keyedFromRoot, fixture.GetKeyedService<DisposableService>(Key));
        Assert.Same(keyedFromRoot, fixture.GetKeyedService<DisposableService>(Key, testOutputHelper));
        Assert.Same(fromRoot, fixture.CreateTestInstance<NeedsScopedService>(testOutputHelper).Service);

        var scoped = fixture.GetScopedService<DisposableService>(testOutputHelper);
        await using var scope = fixture.GetAsyncScope();
        var fromScope = scope.ServiceProvider.GetService<DisposableService>();
        Assert.Equal(4, new[] { fromRoot, scoped, fromScope, usePerTestScope ? injected : null }.Distinct().Count());
    }

    [Fact]
    public async Task SwitchOn_OtherLifetimesBehaveAsInAnyScope()
    {
        await using var fixture = new SwitchFixture(usePerTestScope: true);
        var bed = CreateBed(fixture);

        Assert.Same(fixture.GetService<DisposableSingleton>(), bed.Get<DisposableSingleton>());
        var transient = bed.Get<TransientService>()!;
        Assert.NotSame(transient, bed.Get<TransientService>());

        await FinishTestAsync(fixture);
        Assert.True(transient.IsDisposed);
        Assert.False(fixture.GetService<DisposableSingleton>()!.IsDisposed);
    }

    [Fact]
    public async Task SwitchOn_ServiceProviderIsTheOneOfTheTest()
    {
        await using var fixture = new SwitchFixture(usePerTestScope: true);
        var bed = CreateBed(fixture);

        Assert.Same(bed.Injected, bed.Get<IServiceProvider>()!.GetService<DisposableService>());
    }

    [Fact]
    public async Task SwitchOn_ScopedServicesCanBeInjectedWhileScopesAreValidated()
    {
        await using var switchedOff = new SwitchFixture(usePerTestScope: false, validateScopes: true);
        await using var switchedOn = new SwitchFixture(usePerTestScope: true, validateScopes: true);

        Assert.Throws<InvalidOperationException>(() => CreateBed(switchedOff));
        Assert.NotNull(CreateBed(switchedOn).Injected);
        Assert.Throws<InvalidOperationException>(() => switchedOn.GetService<DisposableService>());
    }

    [Fact]
    public async Task SwitchOn_ConcurrentFirstUseCreatesOneScope()
    {
        await using var fixture = new SwitchFixture(usePerTestScope: true);
        var beds = Enumerable.Range(0, 64).Select(_ => new LazyBed(testOutputHelper, fixture)).ToArray();

        var services = new DisposableService?[beds.Length];
        Parallel.For(0, beds.Length, i => services[i] = beds[i].Get<DisposableService>());

        Assert.NotNull(Assert.Single(services.Distinct()));
    }

    /// <summary>Callbacks, for example from a test server, can run without the context of the test.</summary>
    [Fact]
    public async Task SwitchOn_CodeWithoutATestContextStillGetsTheScopeOfItsTest()
    {
        await using var fixture = new SwitchFixture(usePerTestScope: true);
        var bed = new LazyBed(testOutputHelper, fixture);

        var service = await OutsideAnyTest(bed.Get<DisposableService>);

        Assert.Same(CreateBed(fixture).Injected, service);
        await FinishTestAsync(fixture);
        Assert.Equal(1, service!.DisposeCount);
    }

    [Fact]
    public async Task SwitchOn_ScopeCanBeReleasedMoreThanOnce()
    {
        var fixture = new SwitchFixture(usePerTestScope: true);
        var service = CreateBed(fixture).Injected!;

        await FinishTestAsync(fixture);
        await FinishTestAsync(fixture);
        await fixture.DisposeAsync();

        Assert.Equal(1, service.DisposeCount);
    }

    /// <summary>
    /// A test that timed out can still be running when its scope is released. A new scope would have no test left
    /// to release it.
    /// </summary>
    [Fact]
    public async Task SwitchOn_TestClassCannotResolveOnceItsScopeIsReleased()
    {
        await using var fixture = new SwitchFixture(usePerTestScope: true);
        var bed = CreateBed(fixture);

        await FinishTestAsync(fixture);

        Assert.Throws<ObjectDisposedException>(bed.Get<DisposableService>);
        Assert.Throws<ObjectDisposedException>(() => bed.GetKeyed<DisposableService>(Key));
    }

    [Fact]
    public async Task Switch_CanDependOnConfigurationAndIsReadOnce()
    {
        await using var fixture = new SwitchFromConfigurationFixture();
        var bed = new ConfiguredBed(testOutputHelper, fixture);

        Assert.NotNull(bed.First);
        Assert.Same(bed.First, bed.Second);
        // It was on, so the default options validate scopes.
        Assert.Throws<InvalidOperationException>(fixture.GetService<DisposableService>);
        Assert.Equal(1, fixture.TimesRead);
    }

    private sealed class SwitchFromConfigurationFixture : TestBedFixture
    {
        public int TimesRead { get; private set; }

        protected override bool UsePerTestScope
        {
            get
            {
                TimesRead++;
                return Configuration?["Marker"] == "from-appsettings";
            }
        }

        protected override IEnumerable<TestAppSettings> GetTestAppSettings() => [new() { Filename = "appsettings.json" }];

        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services.AddScoped<DisposableService>();
    }

    private sealed class ConfiguredBed(ITestOutputHelper testOutputHelper, SwitchFromConfigurationFixture fixture)
        : TestBedWithDI<SwitchFromConfigurationFixture>(testOutputHelper, fixture)
    {
        [Inject] public DisposableService? First { get; private set; }

        [Inject] public DisposableService? Second { get; private set; }
    }

    /// <summary>Extensions that retry a test create the test class again for each attempt.</summary>
    [Fact]
    public async Task SwitchOn_TestThatRunsAgainGetsANewScope()
    {
        await using var fixture = new SwitchFixture(usePerTestScope: true);
        var firstRun = CreateBed(fixture).Injected!;
        await FinishTestAsync(fixture);

        var secondRun = CreateBed(fixture).Injected!;

        Assert.NotSame(firstRun, secondRun);
        Assert.Equal(0, secondRun.DisposeCount);
    }

    [Fact]
    public async Task SwitchOn_WithoutACurrentTest_ScopeLivesUntilTheFixtureIsDisposed()
    {
        var fixture = new SwitchFixture(usePerTestScope: true);
        var service = (await OutsideAnyTest(() => CreateBed(fixture))).Injected!;
        Assert.Same(service, (await OutsideAnyTest(() => CreateBed(fixture))).Injected);
        Assert.NotSame(service, CreateBed(fixture).Injected);

        await FinishTestAsync(fixture);
        Assert.Equal(0, service.DisposeCount);

        await fixture.DisposeAsync();
        Assert.Equal(1, service.DisposeCount);
    }

    private Bed CreateBed(SwitchFixture fixture) => new(testOutputHelper, fixture);

    private static DisposableService FromRoot(SwitchFixture fixture, string? key = null)
        => key is null ? fixture.GetService<DisposableService>()! : fixture.GetKeyedService<DisposableService>(key)!;

    /// <summary>Sends the notification xUnit.net sends to its fixtures when the current test finishes.</summary>
    private static ValueTask FinishTestAsync(TestBedFixture fixture)
        => ((INotifyTestLifecycleAsync)fixture).OnTestFinishedAsync((IXunitTest)TestContext.Current.Test!);

    private static Task<T> OutsideAnyTest<T>(Func<T> action)
    {
        using (ExecutionContext.SuppressFlow())
        {
            return Task.Run(() =>
            {
                Assert.Null(TestContext.Current.Test);
                return action();
            });
        }
    }

    private sealed class SwitchFixture(bool usePerTestScope, bool validateScopes = false) : TestBedFactoryFixture
    {
        protected override bool UsePerTestScope => usePerTestScope;

        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services
                .AddSingleton<DisposableSingleton>()
                .AddTransient<TransientService>()
                .AddScoped<DisposableService>()
                .AddKeyedScoped<DisposableService>(Key);

        protected override ServiceProviderOptions? GetServiceProviderOptions() => new() { ValidateScopes = validateScopes };
    }

    private sealed class NeedsScopedService(DisposableService service)
    {
        public DisposableService Service { get; } = service;
    }

    private sealed class TransientService : IDisposable
    {
        public bool IsDisposed { get; private set; }

        public void Dispose() => IsDisposed = true;
    }

    /// <summary>Resolves nothing until it is asked to.</summary>
    private class LazyBed(ITestOutputHelper testOutputHelper, SwitchFixture fixture) : TestBedWithDI<SwitchFixture>(testOutputHelper, fixture)
    {
        public T? Get<T>() => GetService<T>();

        public T? GetKeyed<T>(string key) => GetKeyedService<T>(key);

        public T? GetScoped<T>() => GetScopedService<T>();

        public object? Resolve(Type type, string? key = null) => ResolveService(type, key);
    }

    private sealed class Bed(ITestOutputHelper testOutputHelper, SwitchFixture fixture) : LazyBed(testOutputHelper, fixture)
    {
        [Inject] public DisposableService? Injected { get; private set; }

        [Inject(Required = true)] public DisposableService? InjectedRequired { get; private set; }

        [Inject(Key)] public DisposableService? InjectedKeyed { get; private set; }
    }
}
