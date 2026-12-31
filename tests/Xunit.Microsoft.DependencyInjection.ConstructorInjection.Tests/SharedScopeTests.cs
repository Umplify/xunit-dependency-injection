namespace Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests;

#pragma warning disable xUnit1000 // The classes that InnerTestRun runs must not be found by the real run.

/// <summary>
/// Checks that a test never sees two instances of a scoped service just because it asks for it in different ways,
/// and that classes without injected constructor parameters behave as if constructor injection were off.
/// </summary>
public class SharedScopeTests
{
    [Theory]
    [InlineData(typeof(SwitchOff))]
    [InlineData(typeof(SwitchOn))]
    [InlineData(typeof(SwitchOffAndReplacedHook))]
    public async Task ClassWithAnInjectedParameter_HasOneScopeForEverything(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        run.AssertPassed();
    }

    internal class SwitchOff(ScopeOffFixture fixture, RecordedService service) : EveryWay<ScopeOffFixture>(fixture, service);

    internal class SwitchOn(ScopeOnFixture fixture, RecordedService service) : EveryWay<ScopeOnFixture>(fixture, service);

    internal class SwitchOffAndReplacedHook(ScopeOffHookFixture fixture, RecordedService service)
        : EveryWay<ScopeOffHookFixture>(fixture, service);

    internal abstract class EveryWay<TFixture>(TFixture fixture, RecordedService service) : TestBedWithDI<TFixture>(fixture)
        where TFixture : TestBedFixture
    {
        [Inject] private RecordedService? Property { get; set; }

        [Fact]
        public void Test()
        {
            Assert.NotNull(service);
            Assert.Same(service, Property);
            Assert.Same(service, GetService<RecordedService>());
            Assert.Same(service, ResolveService(typeof(RecordedService)));
            Assert.Same(service, GetKeyedService<RecordedService>("same"));

            // These are documented to be different.
            Assert.NotSame(service, GetScopedService<RecordedService>());
            Assert.NotSame(service, _fixture.GetScopedService<RecordedService>(_testOutputHelper));
            if (_fixture is ScopeOnFixture)
            {
                Assert.Throws<InvalidOperationException>(_fixture.GetService<RecordedService>);
            }
            else
            {
                Assert.NotSame(service, _fixture.GetService<RecordedService>());
            }
        }
    }

    /// <summary>The container refuses to resolve scoped services from its root here.</summary>
    [Fact]
    public async Task ScopesAreValidated_ScopedServicesCanStillBeInjected()
    {
        var run = await InnerTestRun.RunAsync(typeof(ValidatesScopes));

        run.AssertPassed();
    }

    internal class ValidatesScopes(ValidatesScopesFixture fixture, RecordedService service)
        : TestBedWithDI<ValidatesScopesFixture>(fixture)
    {
        [Inject(Required = true)] private RecordedService Property { get; set; } = null!;

        [Fact]
        public void Test()
        {
            Assert.Same(service, Property);
            Assert.Throws<InvalidOperationException>(_fixture.GetService<RecordedService>);
        }
    }

    public class ValidatesScopesFixture : ScopeOffFixture
    {
        protected override ServiceProviderOptions? GetServiceProviderOptions() => new() { ValidateScopes = true };
    }

    /// <summary>
    /// The one way in which turning constructor injection on changes an existing test class: the parameter used to keep
    /// its default.
    /// </summary>
    [Fact]
    public async Task OptionalParameterWithAService_IsInjectedAndSharesItsScope()
    {
        var run = await InnerTestRun.RunAsync(typeof(OptionalParameterWithAService));

        run.AssertPassed();
        Assert.Equal(["service 1 created", "service 1 released", "fixture disposed"], run.Events);
    }

    internal class OptionalParameterWithAService(ScopeOffFixture fixture, RecordedService? service = null)
        : TestBedWithDI<ScopeOffFixture>(fixture)
    {
        [Inject] private RecordedService? Property { get; set; }

        [Fact]
        public void Test()
        {
            Assert.NotNull(service);
            Assert.Same(service, Property);
        }
    }

    /// <summary>
    /// A test bed that the test creates itself. It belongs to the same test, so it shares the scope as well.
    /// </summary>
    [Fact]
    public async Task TestBedCreatedByTheTest_SharesTheScope()
    {
        var run = await InnerTestRun.RunAsync(typeof(CreatesATestBed));

        run.AssertPassed();
    }

    internal class CreatesATestBed(ScopeOffFixture fixture, RecordedService service) : TestBedWithDI<ScopeOffFixture>(fixture)
    {
        [Fact]
        public void Test() => Assert.Same(service, new Another(_fixture).Property);

        internal class Another(ScopeOffFixture fixture) : TestBedWithDI<ScopeOffFixture>(fixture)
        {
            [Inject] public RecordedService? Property { get; set; }
        }
    }

    [Theory]
    [InlineData(typeof(OnlyTheFixture))]
    [InlineData(typeof(OptionalParameterWithoutAService))]
    public async Task ClassWithoutAnInjectedParameter_StillUsesTheRootContainer(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        run.AssertPassed();
        Assert.Equal(["service 1 created", "fixture disposed", "service 1 released"], run.Events);
    }

    internal abstract class UsesTheRootContainer(ScopeOffFixture fixture) : TestBedWithDI<ScopeOffFixture>(fixture)
    {
        [Inject] private RecordedService? Property { get; set; }

        [Fact]
        public void Test()
        {
            Assert.NotNull(Property);
            Assert.Same(Property, _fixture.GetService<RecordedService>());
            Assert.Same(Property, GetService<RecordedService>());
        }
    }

    internal class OnlyTheFixture(ScopeOffFixture fixture) : UsesTheRootContainer(fixture);

    /// <summary>Such a class can exist before constructor injection is turned on, so it must not change.</summary>
    internal class OptionalParameterWithoutAService(ScopeOffFixture fixture, IUnregistered? service = null)
        : UsesTheRootContainer(fixture)
    {
        public IUnregistered? Service { get; } = service;
    }

    /// <summary>
    /// For example a test that is abandoned after a timeout but goes on running. The root container would give it an
    /// instance that lasts as long as the fixture.
    /// </summary>
    [Fact]
    public async Task ServiceRequestedAfterTheScopeWasReleased_IsNotTakenFromTheRootContainer()
    {
        var run = await InnerTestRun.RunAsync(typeof(IsUsedAfterItsTest));

        run.AssertPassed(count: 2);
    }

    internal class IsUsedAfterItsTest(KeepsATestClassFixture fixture, RecordedService service)
        : TestBedWithDI<KeepsATestClassFixture>(fixture)
    {
        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public void Test(int row)
        {
            Assert.InRange(row, 1, 2);
            Assert.False(service.IsDisposed);
            if (_fixture.InstanceOfAnEarlierTest is { } earlier)
            {
                Assert.Throws<ObjectDisposedException>(earlier.GetService<RecordedService>);
            }
            _fixture.InstanceOfAnEarlierTest = this;
        }
    }

    public class KeepsATestClassFixture : ScopeOffFixture
    {
        internal IsUsedAfterItsTest? InstanceOfAnEarlierTest { get; set; }
    }
}
