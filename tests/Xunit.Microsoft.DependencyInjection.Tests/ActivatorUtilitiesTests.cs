namespace Xunit.Microsoft.DependencyInjection.Tests;

/// <summary>
/// Creating objects with <see cref="ActivatorUtilities"/> and the services of a fixture, as described in MIGRATION.md for
/// users of <c>TestBedFactoryFixture</c>, which was removed in 13.0. The guide relies on how <see cref="ActivatorUtilities"/>
/// behaves, so these tests also show if a later version of it changes.
/// </summary>
public class ActivatorUtilitiesTests(ITestOutputHelper testOutputHelper)
{
    private const string Key = "key";

    [Theory]
    [InlineData(typeof(NeedsScoped))]
    [InlineData(typeof(NeedsKeyedScoped))]
    [InlineData(typeof(HasAnOptionalScopedParameter))]
    [InlineData(typeof(HasAnotherConstructor))]
    public async Task WithAScope_UsesItsScopedServices(Type type)
    {
        await using var fixture = new Fixture();
        await using var scope = fixture.GetAsyncScope();
        var service = type == typeof(NeedsKeyedScoped)
            ? scope.ServiceProvider.GetKeyedService<DisposableService>(Key)
            : scope.ServiceProvider.GetService<DisposableService>();

        Assert.NotNull(service);
        Assert.Same(service, ((NeedsScoped)ActivatorUtilities.CreateInstance(scope.ServiceProvider, type)).Service);
    }

    /// <summary>The table in "Replacing TestBedFactoryFixture" in MIGRATION.md, row by row.</summary>
    [Fact]
    public async Task CreateInstance_BehavesAsTheMigrationGuideSays()
    {
        await using var fixture = new Fixture();
        await using var scope = fixture.GetAsyncScope();
        T New<T>(params object[] arguments) => ActivatorUtilities.CreateInstance<T>(scope.ServiceProvider, arguments);

        // [FromKeyedService] is ignored, without an error if there is a service without a key.
        Assert.Equal("plain", New<NeedsKeyed>().Name);
        Assert.Equal("keyed", New<NeedsKeyedMigrated>().Name);

        // A key does not have to be a string.
        Assert.Equal("enum", New<NeedsEnumKeyed>().Name);

        // Only public constructors.
        Assert.Throws<InvalidOperationException>(() => New<HasAnInternalConstructor>());

        // The output helper and the fixture are arguments.
        Assert.Throws<InvalidOperationException>(() => New<NeedsOutputAndFixture>());
        Assert.Same(fixture, New<NeedsOutputAndFixture>(testOutputHelper, fixture).Fixture);

        // Another public constructor that fits is used without an error.
        Assert.Equal("public", New<HasAnInternalAndAPublicConstructor>().Used);
        Assert.Equal("no output", New<HasAConstructorWithOutput>().Used);
        Assert.Equal("output", New<HasAConstructorWithOutput>(testOutputHelper).Used);

        // Every argument is used, and only once.
        Assert.Throws<InvalidOperationException>(() => New<NeedsNamed>("unused"));
        Assert.Throws<InvalidOperationException>(() => New<NeedsTwoStrings>("a"));
        Assert.Equal("ab", New<NeedsTwoStrings>("a", "b").Value);

        // Two constructors of the same length.
        Assert.StartsWith("Multiple constructors", Assert.Throws<InvalidOperationException>(() => New<HasTwoEqualConstructors>()).Message);
        Assert.Equal("scoped", New<HasTwoEqualConstructorsMigrated>().Used);

        // The marked constructor is used, even if it is not the longest.
        Assert.Equal("marked", New<HasAMarkedConstructor>().Used);

        // Errors are not swallowed, neither those of a constructor nor those of a registered service.
        Assert.Equal("boom", Assert.Throws<NotSupportedException>(() => New<FailsWithAService>()).Message);
        Assert.Throws<InvalidOperationException>(() => New<HasAnOptionalBrokenParameter>());

        // Optional parameters that are not registered, and the longest constructor that can be used.
        Assert.Equal(5, New<HasOptionalParameters>().Number);
        Assert.Equal(1, New<HasThreeConstructors>().ParameterCount);
    }

    /// <summary>The way in the migration guide to share scoped services with the <c>[Inject]</c> properties.</summary>
    [Fact]
    public async Task WithTheScopeOfTheTest_SharesScopedServices()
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

    private sealed class Fixture : TestBedFixture
    {
        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services
                .AddScoped<DisposableService>()
                .AddKeyedScoped<DisposableService>(Key)
                .AddTransient(_ => new Named("plain"))
                .AddKeyedTransient(Key, (_, _) => new Named("keyed"))
                .AddKeyedTransient(EnumKey.One, (_, _) => new Named("enum"))
                .AddTransient<ServiceWithMissingDependency>();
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
}
