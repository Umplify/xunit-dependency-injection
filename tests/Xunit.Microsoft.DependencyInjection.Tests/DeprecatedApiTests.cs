using Microsoft.Extensions.Logging;
using System.Reflection;
using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Tests;

/// <summary>
/// The APIs that are deprecated in 12.0 and planned to be removed in 13.0: which ones they are, what the compiler says about them, and
/// that they still do what they did.
/// </summary>
public class DeprecatedApiTests(ITestOutputHelper testOutputHelper)
{
    private const string Key = "key";

    /// <summary>The deprecated members, with the replacement that their message must name.</summary>
    private static readonly Dictionary<string, string> _deprecated = new()
    {
        ["TestBedFixture.GetServiceProvider(ITestOutputHelper)"] = "Use GetServiceProvider() ",
        ["TestBedFixture.GetService(ITestOutputHelper)"] = "Use GetService<T>() ",
        ["TestBedFixture.GetKeyedService(String, ITestOutputHelper)"] = "Use GetKeyedService<T>(key) ",
        ["TestBedFixture.GetScopedService(ITestOutputHelper)"] = "Use GetScopedService<T>() ",
        ["TestBedFixture.GetAsyncScope(ITestOutputHelper)"] = "Use GetAsyncScope() ",
        ["TestBedFactoryFixture"] = "ActivatorUtilities.CreateInstance<T>(scope.ServiceProvider, ...)",
    };

    [Fact]
    public void ExactlyTheseMembersAreObsolete()
    {
        const BindingFlags all =
            BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        var obsolete = typeof(TestBedFixture).Assembly.GetTypes()
            .SelectMany(type => type.GetMembers(all).Prepend(type))
            // A nested type is listed twice, on its own and as a member.
            .Distinct()
            .Where(member => member.IsDefined(typeof(ObsoleteAttribute)))
            .Select(GetName);

        Assert.Equal(_deprecated.Keys.Order(), obsolete.Order());
    }

    public static TheoryData<string> Deprecated => [.. _deprecated.Keys];

    [Theory]
    [MemberData(nameof(Deprecated))]
    public void Attribute_IsAWarningThatCanBeSilencedAloneAndNamesTheReplacement(string name)
    {
        var attribute = typeof(TestBedFixture).Assembly.GetExportedTypes()
            .SelectMany(type => type.GetMembers().Prepend(type))
            .First(member => GetName(member) == name)
            .GetCustomAttribute<ObsoleteAttribute>(inherit: false)!;

        Assert.False(attribute.IsError);
        Assert.Equal("XUDI0001", attribute.DiagnosticId);
        // An anchor is case-sensitive, so this is not the ID.
        Assert.Equal("https://umplify.github.io/xunit-dependency-injection/DIAGNOSTICS.html#xudi0001", attribute.UrlFormat);
        Assert.Contains(_deprecated[name], attribute.Message);
        Assert.Contains("planned to be removed in 13.0", attribute.Message);
    }

    private static string GetName(MemberInfo member) => member switch
    {
        Type type => type.Name,
        MethodBase method => $"{method.DeclaringType!.Name}.{method.Name}({string.Join(", ", method.GetParameters().Select(parameter => parameter.ParameterType.Name))})",
        _ => $"{member.DeclaringType!.Name}.{member.Name}",
    };

#pragma warning disable XUDI0001 // From here on, the deprecated APIs are called.

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Overloads_DoTheSameAsTheirReplacements(bool usePerTestScope)
    {
        await using var fixture = new Fixture { PerTestScope = usePerTestScope, Options = new() { ValidateScopes = false } };
        var root = fixture.GetServiceProvider(testOutputHelper);

        Assert.Same(fixture.GetServiceProvider(), root);
        Assert.Same(root.GetService<DisposableService>(), fixture.GetService<DisposableService>(testOutputHelper));
        Assert.Same(root.GetKeyedService<DisposableService>(Key), fixture.GetKeyedService<DisposableService>(Key, testOutputHelper));

        var service = fixture.GetScopedService<DisposableService>(testOutputHelper)!;
        await using (var scope = fixture.GetAsyncScope(testOutputHelper))
        {
            Assert.Equal(
                4,
                new[]
                {
                    root.GetService<DisposableService>(),
                    service,
                    fixture.GetScopedService<DisposableService>(testOutputHelper),
                    scope.ServiceProvider.GetService<DisposableService>(),
                }.Distinct().Count());
        }
        Assert.Equal(0, service.DisposeCount);

        await ((INotifyTestLifecycleAsync)fixture).OnTestFinishedAsync((IXunitTest)TestContext.Current.Test!);
        Assert.Equal(1, service.DisposeCount);
    }

    [Fact]
    public async Task Overloads_ExplainScopeErrorsAsTheirReplacementsDo()
    {
        await using var fixture = new Fixture();

        Assert.Equal(
            Assert.Throws<InvalidOperationException>(fixture.GetService<DisposableService>).Message,
            Assert.Throws<InvalidOperationException>(() => fixture.GetService<DisposableService>(testOutputHelper)).Message);
        Assert.Equal(
            Assert.Throws<InvalidOperationException>(() => fixture.GetKeyedService<DisposableService>(Key)).Message,
            Assert.Throws<InvalidOperationException>(() => fixture.GetKeyedService<DisposableService>(Key, testOutputHelper)).Message);
    }

    /// <summary>The only thing the output helper is for.</summary>
    [Fact]
    public async Task OutputHelper_ReceivesOnlyWhatIsLoggedWhileNoTestIsRunning()
    {
        await using var fixture = new Fixture();
        var output = new RecordingOutput();
        var logger = fixture.GetService<ILogger<DeprecatedApiTests>>(output)!;

        logger.LogInformation("during the test");
        await OutsideAnyTest(() => logger.LogInformation("outside a test"));

        Assert.Contains("outside a test", Assert.Single(output.Lines));
        Assert.Contains("during the test", testOutputHelper.Output);
    }

    [Theory]
    [InlineData(typeof(NeedsScoped))]
    [InlineData(typeof(NeedsKeyedScoped))]
    [InlineData(typeof(HasAnOptionalScopedParameter))]
    [InlineData(typeof(HasAnotherConstructor))]
    public async Task CreateTestInstance_ScopedService_SaysToUseAScope(Type type)
    {
        await using var fixture = new Fixture();

        var exception = Assert.Throws<InvalidOperationException>(() => fixture.CreateTestInstance(type, testOutputHelper));

        Assert.StartsWith($"Cannot create {type.Name}: resolving its constructor parameter DisposableService service", exception.Message);
        Assert.Contains($"Use ActivatorUtilities.CreateInstance<{type.Name}>(scope.ServiceProvider, ...) with a scope from GetAsyncScope()", exception.Message);
        Assert.Contains("needs a public constructor, [FromKeyedServices] instead of [FromKeyedService]", exception.Message);
        Assert.Contains("override GetServiceProviderOptions() in Fixture and return new() { ValidateScopes = false }", exception.Message);
        Assert.Equal("Microsoft.Extensions.DependencyInjection", exception.InnerException!.Source);

        // The advice works, and so does passing the service, as in earlier versions.
        await using var scope = fixture.GetAsyncScope();
        var service = type == typeof(NeedsKeyedScoped)
            ? scope.ServiceProvider.GetKeyedService<DisposableService>(Key)
            : scope.ServiceProvider.GetService<DisposableService>();
        Assert.Same(service, ((NeedsScoped)ActivatorUtilities.CreateInstance(scope.ServiceProvider, type)).Service);
        Assert.Same(service, ((NeedsScoped)fixture.CreateTestInstance(type, testOutputHelper, service!)).Service);
    }

    [Theory]
    [InlineData(typeof(NeedsScoped))]
    [InlineData(typeof(NeedsKeyedScoped))]
    [InlineData(typeof(HasAnOptionalScopedParameter))]
    [InlineData(typeof(HasAnotherConstructor))]
    public async Task CreateTestInstance_WithoutValidation_UsesTheRootContainer(Type type)
    {
        await using var fixture = new Fixture { Options = new() { ValidateScopes = false } };

        var instance = Assert.IsType<NeedsScoped>(fixture.CreateTestInstance(type, testOutputHelper), exactMatch: false);

        Assert.Same(
            type == typeof(NeedsKeyedScoped) ? fixture.GetKeyedService<DisposableService>(Key) : fixture.GetService<DisposableService>(),
            instance.Service);
    }

    /// <summary>The table for <c>CreateTestInstance</c> in "Replacing TestBedFactoryFixture" in MIGRATION.md, row by row.</summary>
    [Fact]
    public async Task CreateTestInstance_DiffersFromActivatorUtilitiesAsTheMigrationGuideSays()
    {
        await using var fixture = new Fixture();
        await using var scope = fixture.GetAsyncScope();
        T Old<T>(params object[] arguments) where T : class => fixture.CreateTestInstance<T>(testOutputHelper, arguments);
        T New<T>(params object[] arguments) => ActivatorUtilities.CreateInstance<T>(scope.ServiceProvider, arguments);

        // [FromKeyedService] is ignored, without an error if there is a service without a key.
        Assert.Equal("keyed", Old<NeedsKeyed>().Name);
        Assert.Equal("plain", New<NeedsKeyed>().Name);
        Assert.Equal("keyed", New<NeedsKeyedMigrated>().Name);

        // A key that is not a string was ignored before.
        Assert.Equal("plain", Old<NeedsEnumKeyed>().Name);
        Assert.Equal("enum", New<NeedsEnumKeyed>().Name);

        // Only public constructors.
        Assert.NotNull(Old<HasAnInternalConstructor>());
        Assert.Throws<InvalidOperationException>(() => New<HasAnInternalConstructor>());

        // The output helper and the fixture are arguments.
        Assert.Same(fixture, Old<NeedsOutputAndFixture>().Fixture);
        Assert.Throws<InvalidOperationException>(() => New<NeedsOutputAndFixture>());
        Assert.Same(fixture, New<NeedsOutputAndFixture>(testOutputHelper, fixture).Fixture);

        // Another public constructor that fits is used without an error.
        Assert.Equal("internal", Old<HasAnInternalAndAPublicConstructor>().Used);
        Assert.Equal("public", New<HasAnInternalAndAPublicConstructor>().Used);
        Assert.Equal("output", Old<HasAConstructorWithOutput>().Used);
        Assert.Equal("no output", New<HasAConstructorWithOutput>().Used);
        Assert.Equal("output", New<HasAConstructorWithOutput>(testOutputHelper).Used);

        // Every argument is used, and only once.
        Assert.Equal("plain", Old<NeedsNamed>("unused").Name);
        Assert.Throws<InvalidOperationException>(() => New<NeedsNamed>("unused"));
        Assert.Equal("aa", Old<NeedsTwoStrings>("a").Value);
        Assert.Throws<InvalidOperationException>(() => New<NeedsTwoStrings>("a"));
        Assert.Equal("aa", Old<NeedsTwoStrings>("a", "b").Value);
        Assert.Equal("ab", New<NeedsTwoStrings>("a", "b").Value);

        // Two constructors of the same length.
        Assert.NotNull(Old<HasTwoEqualConstructors>());
        Assert.StartsWith("Multiple constructors", Assert.Throws<InvalidOperationException>(() => New<HasTwoEqualConstructors>()).Message);
        Assert.Equal("scoped", New<HasTwoEqualConstructorsMigrated>().Used);

        // The marked constructor is used, even if it is not the longest.
        Assert.Equal("longest", Old<HasAMarkedConstructor>().Used);
        Assert.Equal("marked", New<HasAMarkedConstructor>().Used);

        // Errors are not swallowed, neither those of a constructor nor those of a registered service.
        Assert.Equal("", Old<FailsWithAService>().Name);
        Assert.Equal("boom", Assert.Throws<NotSupportedException>(() => New<FailsWithAService>()).Message);
        Assert.Null(Old<HasAnOptionalBrokenParameter>().Service);
        Assert.Throws<InvalidOperationException>(() => New<HasAnOptionalBrokenParameter>());

        // The same: optional parameters that are not registered, and the longest constructor that can be used.
        Assert.Equal(5, Old<HasOptionalParameters>().Number);
        Assert.Equal(5, New<HasOptionalParameters>().Number);
        Assert.Equal(1, Old<HasThreeConstructors>().ParameterCount);
        Assert.Equal(1, New<HasThreeConstructors>().ParameterCount);
    }

    /// <summary>The way in the migration guide to share scoped services with the <c>[Inject]</c> properties.</summary>
    [Fact]
    public async Task ActivatorUtilities_WithTheScopeOfTheTest_SharesScopedServices()
    {
        await using var fixture = new Fixture();
        var bed = new Bed(testOutputHelper, fixture);
        await using var scope = fixture.GetAsyncScope();

        Assert.Same(bed.Injected, bed.Create<NeedsScoped>().Service);
        Assert.NotSame(bed.Injected, ActivatorUtilities.CreateInstance<NeedsScoped>(scope.ServiceProvider).Service);
    }

    private sealed class Bed(ITestOutputHelper output, Fixture fixture) : TestBedWithDI<Fixture>(output, fixture)
    {
        [Inject] public DisposableService Injected { get; private set; } = null!;

        public T Create<T>() => ActivatorUtilities.CreateInstance<T>(GetService<IServiceProvider>()!);
    }

    private static Task OutsideAnyTest(Action action)
    {
        using (ExecutionContext.SuppressFlow())
        {
            return Task.Run(() =>
            {
                Assert.Null(TestContext.Current.Test);
                action();
            });
        }
    }

    private sealed class Fixture : TestBedFactoryFixture
    {
        public bool PerTestScope { get; init; } = true;

        public ServiceProviderOptions? Options { get; init; }

        protected override bool UsePerTestScope => PerTestScope;

        protected override ServiceProviderOptions? GetServiceProviderOptions() => Options ?? base.GetServiceProviderOptions();

        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services
                .AddScoped<DisposableService>()
                .AddKeyedScoped<DisposableService>(Key)
                .AddTransient(_ => new Named("plain"))
                .AddKeyedTransient(Key, (_, _) => new Named("keyed"))
                .AddKeyedTransient(EnumKey.One, (_, _) => new Named("enum"))
                .AddTransient<ServiceWithMissingDependency>();
    }

#pragma warning restore XUDI0001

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

    private sealed record Named(string Name);

    private class NeedsNamed(Named named)
    {
        public string Name { get; } = named.Name;
    }

    private sealed class NeedsKeyed([FromKeyedService(Key)] Named named) : NeedsNamed(named);

    private sealed class NeedsKeyedMigrated([FromKeyedServices(Key)] Named named) : NeedsNamed(named);

    private enum EnumKey { One }

    private sealed class NeedsEnumKeyed([FromKeyedServices(EnumKey.One)] Named named) : NeedsNamed(named);

    private sealed class HasAnInternalAndAPublicConstructor
    {
        public HasAnInternalAndAPublicConstructor() => Used = "public";

        internal HasAnInternalAndAPublicConstructor(Named named) => Used = named is null ? "" : "internal";

        public string Used { get; }
    }

    private sealed class HasAConstructorWithOutput
    {
        public HasAConstructorWithOutput(Named named) => Used = named is null ? "" : "no output";

        public HasAConstructorWithOutput(Named named, ITestOutputHelper output) => Used = named is null || output is null ? "" : "output";

        public string Used { get; }
    }

    private sealed class HasAMarkedConstructor
    {
        [ActivatorUtilitiesConstructor]
        public HasAMarkedConstructor() => Used = "marked";

        public HasAMarkedConstructor(Named named) => Used = named is null ? "" : "longest";

        public string Used { get; }
    }

    private sealed class HasAnInternalConstructor
    {
        internal HasAnInternalConstructor(Named named) => ArgumentNullException.ThrowIfNull(named);
    }

    private sealed class NeedsOutputAndFixture(ITestOutputHelper output, TestBedFixture fixture)
    {
        public ITestOutputHelper Output { get; } = output;

        public TestBedFixture Fixture { get; } = fixture;
    }

    private sealed class NeedsTwoStrings(string first, string second)
    {
        public string Value { get; } = first + second;
    }

    private class HasTwoEqualConstructors
    {
        public HasTwoEqualConstructors(Named named) => Used = named.Name;

        public HasTwoEqualConstructors(DisposableService service) => Used = service is null ? "" : "scoped";

        public string Used { get; }
    }

    private sealed class HasTwoEqualConstructorsMigrated : HasTwoEqualConstructors
    {
        public HasTwoEqualConstructorsMigrated(Named named) : base(named) { }

        [ActivatorUtilitiesConstructor]
        public HasTwoEqualConstructorsMigrated(DisposableService service) : base(service) { }
    }

    private sealed class FailsWithAService
    {
        public FailsWithAService() { }

        public FailsWithAService(Named named) => throw new NotSupportedException("boom", new ArgumentException(named.Name));

        public string Name { get; } = "";
    }

    private sealed class HasAnOptionalBrokenParameter(ServiceWithMissingDependency? service = null)
    {
        public ServiceWithMissingDependency? Service { get; } = service;
    }

    private sealed class HasOptionalParameters(UnregisteredService? service = null, int number = 5)
    {
        public UnregisteredService? Service { get; } = service;

        public int Number { get; } = number;
    }

    private sealed class HasThreeConstructors(int parameterCount)
    {
        public HasThreeConstructors() : this(0) { }

        public HasThreeConstructors(Named named) : this(named is null ? -1 : 1) { }

        public HasThreeConstructors(Named named, UnregisteredService service) : this(named is null || service is null ? -1 : 2) { }

        public int ParameterCount { get; } = parameterCount;
    }

    private sealed class RecordingOutput : ITestOutputHelper
    {
        public List<string> Lines { get; } = [];

        public string Output => string.Join(Environment.NewLine, Lines);

        public void Write(string message) => Lines.Add(message);

        public void Write(string format, params object[] args) => Write(string.Format(format, args));

        public void WriteLine(string message) => Write(message);

        public void WriteLine(string format, params object[] args) => Write(string.Format(format, args));
    }
}
