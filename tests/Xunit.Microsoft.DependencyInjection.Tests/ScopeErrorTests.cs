namespace Xunit.Microsoft.DependencyInjection.Tests;

/// <summary>
/// From 12.0 the container validates scopes by default. These tests pin what users read when it refuses a service, which
/// depends on the wording of the container's own messages, and that every way out in there works.
/// </summary>
public class ScopeErrorTests(ITestOutputHelper testOutputHelper)
{
    private const string Key = "key";
    private const string UseAScope = "Use GetScopedService<T>() or GetAsyncScope()";
    private const string UseAScopeWithTheKey = "Use ServiceProvider.GetKeyedService<T>(key) of a scope from GetAsyncScope()";
    private const string ChangeTheLifetime = "Register the singleton as scoped, or the scoped service as a singleton.";
    private const string OptOut = "override GetServiceProviderOptions() in Fixture and return new() { ValidateScopes = false }";

    private static readonly Dictionary<string, Func<Fixture, ITestOutputHelper, object?>> _fixtureMethods = new()
    {
        ["GetService<T>()"] = (fixture, _) => fixture.GetService<DisposableService>(),
        ["GetService<T>(output)"] = (fixture, output) => fixture.GetService<DisposableService>(output),
        ["GetService<T>(), of a collection"] = (fixture, _) => fixture.GetService<IEnumerable<DisposableService>>(),
        ["GetKeyedService<T>(key)"] = (fixture, _) => fixture.GetKeyedService<DisposableService>(Key),
        ["GetKeyedService<T>(key, output)"] = (fixture, output) => fixture.GetKeyedService<DisposableService>(Key, output),
        ["GetService<T>(), needs a scoped service"] = (fixture, _) => fixture.GetService<NeedsScoped>(),
        ["GetService<T>(), has a factory"] = (fixture, _) => fixture.GetService<MadeByAFactory>(),
    };

    public static TheoryData<string> FixtureMethods => [.. _fixtureMethods.Keys];

    [Theory]
    [MemberData(nameof(FixtureMethods))]
    public async Task MethodOfTheFixture_SaysHowToUseAScope(string method)
    {
        await using var fixture = new Fixture();

        var exception = Assert.Throws<InvalidOperationException>(() => _fixtureMethods[method](fixture, testOutputHelper));

        AssertExplains(exception, method.StartsWith("GetKeyedService") ? UseAScopeWithTheKey : UseAScope, OptOut);
    }

    [Theory]
    [MemberData(nameof(FixtureMethods))]
    public async Task MethodOfTheFixture_OptOut_UsesTheRootContainer(string method)
    {
        await using var fixture = new Fixture { Options = new() { ValidateScopes = false } };

        Assert.NotNull(_fixtureMethods[method](fixture, testOutputHelper));
    }

    /// <summary>Tests share scoped services then, which the root container would not allow with validation.</summary>
    [Theory]
    [MemberData(nameof(FixtureMethods))]
    public async Task MethodOfTheFixture_WithoutPerTestScope_UsesTheRootContainer(string method)
    {
        await using var fixture = new Fixture { PerTestScope = false };

        Assert.NotNull(_fixtureMethods[method](fixture, testOutputHelper));
    }

    private static readonly Dictionary<string, Func<Fixture, ITestOutputHelper, object?>> _waysToGetASingleton = new()
    {
        ["fixture.GetService<T>()"] = (fixture, _) => fixture.GetService<KeepsScoped>(),
        ["fixture.GetScopedService<T>()"] = (fixture, _) => fixture.GetScopedService<KeepsScoped>(),
        ["fixture.GetScopedService<T>(), has a factory"] = (fixture, _) => fixture.GetScopedService<KeepsScopedFromAFactory>(),
        ["GetService<T>()"] = (fixture, output) => new Bed(output, fixture).Get<KeepsScoped>(),
        ["GetService<T>(), has a factory"] = (fixture, output) => new Bed(output, fixture).Get<KeepsScopedFromAFactory>(),
        ["GetKeyedService<T>(key)"] = (fixture, output) => new Bed(output, fixture).GetKeyed<KeepsScoped>(Key),
        ["[Inject]"] = (fixture, output) => new InjectsASingleton(output, fixture).Service,
    };

    public static TheoryData<string> WaysToGetASingleton => [.. _waysToGetASingleton.Keys];

    [Theory]
    [MemberData(nameof(WaysToGetASingleton))]
    public async Task SingletonWithAScopedService_SaysToChangeTheLifetime(string way)
    {
        await using var fixture = new Fixture();

        var exception = Assert.Throws<InvalidOperationException>(() => _waysToGetASingleton[way](fixture, testOutputHelper));

        AssertExplains(exception, ChangeTheLifetime, OptOut);
        Assert.DoesNotContain(UseAScope, exception.Message);
        Assert.DoesNotContain("Required = false", exception.Message);
    }

    [Theory]
    [MemberData(nameof(WaysToGetASingleton))]
    public async Task SingletonWithAScopedService_OptOut_IsResolved(string way)
    {
        await using var fixture = new Fixture { Options = new() { ValidateScopes = false } };

        Assert.NotNull(_waysToGetASingleton[way](fixture, testOutputHelper));
    }

    /// <summary>A combination that only a fixture with overrides for both can have.</summary>
    [Fact]
    public async Task ValidationWithoutPerTestScope_SaysToTurnTheScopeOn()
    {
        await using var fixture = new Fixture { PerTestScope = false, Options = new() { ValidateScopes = true } };

        AssertExplains(
            Assert.Throws<InvalidOperationException>(() => new InjectsAScopedService(testOutputHelper, fixture)),
            "InjectsAScopedService.Service", "UsePerTestScope is false in Fixture", OptOut);
        AssertExplains(
            Assert.Throws<InvalidOperationException>(new Bed(testOutputHelper, fixture).Get<DisposableService>),
            "UsePerTestScope is false in Fixture", OptOut);
    }

    /// <summary>These return <see langword="null"/> for every error, so the output is the only place for an explanation.</summary>
    [Fact]
    public async Task ResolveServiceAndOptionalProperty_ExplainInTheTestOutput()
    {
        await using var fixture = new Fixture();
        var output = new RecordingOutput();

        Assert.Null(new Bed(output, fixture).Resolve(typeof(KeepsScoped)));
        Assert.Contains("KeepsScoped was not resolved from Fixture. Cannot consume scoped service", output.Output);
        Assert.Contains(ChangeTheLifetime, output.Output);

        output.Clear();
        Assert.Null(new InjectsAnOptionalSingleton(output, fixture).Service);
        Assert.Contains("KeepsScoped was not resolved from Fixture.", output.Output);

        output.Clear();
        Assert.Null(new Bed(output, fixture).Resolve(typeof(UnregisteredService)));
        Assert.Null(new Bed(output, fixture).Resolve(typeof(ServiceWithMissingDependency)));
        Assert.Empty(output.Output);
    }

    [Fact]
    public async Task ResolveService_OutputIsNotAvailable_StillReturnsNull()
    {
        await using var fixture = new Fixture();

        Assert.Null(new Bed(new RecordingOutput { TestHasFinished = true }, fixture).Resolve(typeof(KeepsScoped)));
    }

    [Theory]
    [InlineData(typeof(NeedsScoped))]
    [InlineData(typeof(NeedsKeyedScoped))]
    [InlineData(typeof(HasAnOptionalScopedParameter))]
    [InlineData(typeof(HasAnotherConstructor))]
    public async Task CreateTestInstance_SaysToPassTheService(Type type)
    {
        await using var fixture = new Fixture();

        var exception = Assert.Throws<InvalidOperationException>(() => fixture.CreateTestInstance(type, testOutputHelper));

        var isKeyed = type == typeof(NeedsKeyedScoped);
        AssertExplains(
            exception, $"Cannot create {type.Name}", "DisposableService service",
            isKeyed ? "GetKeyedService<DisposableService>(key) of a scope from GetAsyncScope()" : "GetScopedService<DisposableService>()",
            OptOut);
        await using var scope = fixture.GetAsyncScope();
        var service = isKeyed
            ? scope.ServiceProvider.GetRequiredKeyedService<DisposableService>(Key)
            : fixture.GetScopedService<DisposableService>()!;
        Assert.Same(service, ((NeedsScoped)fixture.CreateTestInstance(type, testOutputHelper, service)).Service);
    }

    [Theory]
    [InlineData(typeof(NeedsScoped))]
    [InlineData(typeof(NeedsKeyedScoped))]
    [InlineData(typeof(HasAnOptionalScopedParameter))]
    [InlineData(typeof(HasAnotherConstructor))]
    public async Task CreateTestInstance_OptOut_UsesTheRootContainer(Type type)
    {
        await using var fixture = new Fixture { Options = new() { ValidateScopes = false } };

        var instance = Assert.IsType<NeedsScoped>(fixture.CreateTestInstance(type, testOutputHelper), exactMatch: false);

        Assert.Same(
            type == typeof(NeedsKeyedScoped) ? fixture.GetKeyedService<DisposableService>(Key) : fixture.GetService<DisposableService>(),
            instance.Service);
    }

    [Fact]
    public async Task OtherErrors_AreNotChanged()
    {
        await using var fixture = new Fixture();

        Exception[] exceptions =
        [
            Assert.Throws<InvalidOperationException>(fixture.GetService<ServiceWithMissingDependency>),
            Assert.Throws<InvalidOperationException>(fixture.GetScopedService<ServiceWithMissingDependency>),
            Assert.Throws<InvalidOperationException>(new Bed(testOutputHelper, fixture).Get<ServiceWithMissingDependency>),
            Assert.Throws<InvalidOperationException>(fixture.GetService<FailsLikeTheContainer>),
        ];

        Assert.All(exceptions, exception =>
        {
            Assert.Null(exception.InnerException);
            Assert.DoesNotContain("ValidateScopes", exception.Message);
        });
        Assert.StartsWith(
            "Unable to create instance",
            Assert.Throws<InvalidOperationException>(
                () => fixture.CreateTestInstance<ServiceWithMissingDependency>(testOutputHelper)).Message);
    }

    /// <summary>The migration guide is found through this address.</summary>
    [Fact]
    public async Task Message_LinksToTheMigrationGuide()
    {
        await using var fixture = new Fixture();

        var exception = Assert.Throws<InvalidOperationException>(fixture.GetService<DisposableService>);

        Assert.EndsWith(" See https://github.com/Umplify/xunit-dependency-injection#migrating-to-120", exception.Message);
    }

    /// <summary>The message of the container comes first or after the name of the target, and its exception is kept.</summary>
    private static void AssertExplains(InvalidOperationException exception, params string[] advice)
    {
        var original = Assert.IsType<InvalidOperationException>(exception.InnerException);
        Assert.Equal("Microsoft.Extensions.DependencyInjection", original.Source);
        Assert.Contains(original.Message, exception.Message);
        Assert.All(advice, text => Assert.Contains(text, exception.Message));
    }

    private sealed class Fixture : TestBedFactoryFixture
    {
        public bool? PerTestScope { get; init; }

        public ServiceProviderOptions? Options { get; init; }

        protected override bool UsePerTestScope => PerTestScope ?? base.UsePerTestScope;

        protected override ServiceProviderOptions? GetServiceProviderOptions() => Options ?? base.GetServiceProviderOptions();

        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services
                .AddScoped<DisposableService>()
                .AddKeyedScoped<DisposableService>(Key)
                .AddTransient<NeedsScoped>()
                .AddTransient(provider => new MadeByAFactory(provider.GetRequiredService<DisposableService>()))
                .AddSingleton<KeepsScoped>()
                .AddKeyedSingleton<KeepsScoped>(Key)
                .AddSingleton(provider => new KeepsScopedFromAFactory(provider.GetRequiredService<DisposableService>()))
                .AddTransient<ServiceWithMissingDependency>()
                .AddTransient<FailsLikeTheContainer>();
    }

    private class NeedsScoped(DisposableService service)
    {
        public DisposableService Service { get; } = service;
    }

    private sealed class NeedsKeyedScoped([FromKeyedServices(Key)] DisposableService service) : NeedsScoped(service);

    private sealed class HasAnOptionalScopedParameter(DisposableService? service = null) : NeedsScoped(service!);

    private sealed class HasAnotherConstructor(DisposableService service) : NeedsScoped(service)
    {
        public HasAnotherConstructor() : this(null!) { }
    }

    private sealed class MadeByAFactory(DisposableService service) : NeedsScoped(service);

    private sealed class KeepsScoped(DisposableService service) : NeedsScoped(service);

    private sealed class KeepsScopedFromAFactory(DisposableService service) : NeedsScoped(service);

    private sealed class FailsLikeTheContainer
    {
        public FailsLikeTheContainer() => throw new InvalidOperationException("Cannot resolve scoped service 'mine' from root provider.");
    }

    private sealed class Bed(ITestOutputHelper output, Fixture fixture) : TestBedWithDI<Fixture>(output, fixture)
    {
        public T? Get<T>() => GetService<T>();

        public T? GetKeyed<T>(string key) => GetKeyedService<T>(key);

        public object? Resolve(Type type) => ResolveService(type);
    }

    private sealed class InjectsAScopedService(ITestOutputHelper output, Fixture fixture) : TestBedWithDI<Fixture>(output, fixture)
    {
        [Inject] public DisposableService Service { get; private set; } = null!;
    }

    private sealed class InjectsASingleton(ITestOutputHelper output, Fixture fixture) : TestBedWithDI<Fixture>(output, fixture)
    {
        [Inject] public KeepsScoped Service { get; private set; } = null!;
    }

    private sealed class InjectsAnOptionalSingleton(ITestOutputHelper output, Fixture fixture) : TestBedWithDI<Fixture>(output, fixture)
    {
        [Inject(Required = false)] public KeepsScoped? Service { get; private set; }
    }

    private sealed class RecordingOutput : ITestOutputHelper
    {
        public bool TestHasFinished { get; init; }

        public string Output { get; private set; } = "";

        public void Clear() => Output = "";

        public void Write(string message)
        {
            if (TestHasFinished)
            {
                throw new InvalidOperationException("There is no currently active test.");
            }
            Output += message;
        }

        public void Write(string format, params object[] args) => Write(string.Format(format, args));

        public void WriteLine(string message) => Write(message + Environment.NewLine);

        public void WriteLine(string format, params object[] args) => WriteLine(string.Format(format, args));
    }
}
