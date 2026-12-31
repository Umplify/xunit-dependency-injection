namespace Xunit.Microsoft.DependencyInjection.Tests;

/// <summary>
/// Property injection performed by <see cref="TestBedWithDI{TFixture}"/>. The test beds are constructed
/// by hand so that each case can have its own set of properties.
/// </summary>
public class InjectAttributeTests(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
    : IClassFixture<ServicesFixture>
{
    [Fact]
    public void WritableProperties_AreInjectedRegardlessOfAccessibility()
    {
        var bed = new WritableProperties(testOutputHelper, fixture);

        Assert.IsType<Greeter>(bed.PublicGreeter);
        Assert.IsType<Greeter>(bed.PrivateSetterGreeter);
        Assert.IsType<Greeter>(bed.ReadPrivateGreeter());
    }

    [Fact]
    public void NonWritableProperty_IsLeftUntouched()
    {
        var bed = new NonWritableProperty(testOutputHelper, fixture);

        Assert.Null(bed.Greeter);
    }

    [Fact]
    public void UnregisteredService_KeepsThePropertyInitialValue()
    {
        var bed = new UnresolvableProperties(testOutputHelper, fixture);

        Assert.Same(UnresolvableProperties.InitialValue, bed.Unregistered);
    }

    [Fact]
    public void ServiceThatFailsToConstruct_IsLeftNull()
    {
        var bed = new UnresolvableProperties(testOutputHelper, fixture);

        Assert.Null(bed.Broken);
    }

    [Fact]
    public void KeyedProperties_ResolveByKey()
    {
        var bed = new KeyedProperties(testOutputHelper, fixture);

        Assert.IsType<Greeter>(bed.First);
        Assert.IsType<OtherGreeter>(bed.Other);
        Assert.Null(bed.Missing);
        Assert.Null(bed.WithoutKey);
    }

    [Fact]
    public void RequiredUnregisteredService_ThrowsNamingThePropertyServiceAndFixture()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => new RequiredUnregistered(testOutputHelper, fixture));

        Assert.Contains("RequiredUnregistered.Service", exception.Message);
        Assert.Contains(nameof(UnregisteredService), exception.Message);
        Assert.Contains(nameof(ServicesFixture), exception.Message);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public void RequiredServiceThatFailsToConstruct_ThrowsWithTheCause()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => new RequiredBroken(testOutputHelper, fixture));

        Assert.Contains("RequiredBroken.Service", exception.Message);
        Assert.IsType<InvalidOperationException>(exception.InnerException);
    }

    [Fact]
    public void RequiredUnknownKey_ThrowsNamingTheKey()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => new RequiredUnknownKey(testOutputHelper, fixture));

        Assert.Contains("with key \"missing\"", exception.Message);
    }

    private sealed class WritableProperties(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
        : TestBedWithDI<ServicesFixture>(testOutputHelper, fixture)
    {
        [Inject] public IGreeter? PublicGreeter { get; set; }

        [Inject] public IGreeter? PrivateSetterGreeter { get; private set; }

        [Inject] private IGreeter? PrivateGreeter { get; set; }

        public IGreeter? ReadPrivateGreeter() => PrivateGreeter;
    }

    private sealed class NonWritableProperty(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
        : TestBedWithDI<ServicesFixture>(testOutputHelper, fixture)
    {
        [Inject] public IGreeter? Greeter { get; }
    }

    private sealed class UnresolvableProperties : TestBedWithDI<ServicesFixture>
    {
        public static readonly UnregisteredService InitialValue = new();

        public UnresolvableProperties(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
            : base(testOutputHelper, fixture)
        {
        }

        // A property initializer runs before the base constructor injects, so injection could overwrite it.
        [Inject] public UnregisteredService? Unregistered { get; set; } = InitialValue;

        [Inject] public ServiceWithMissingDependency? Broken { get; set; }
    }

    private sealed class KeyedProperties(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
        : TestBedWithDI<ServicesFixture>(testOutputHelper, fixture)
    {
        [Inject("first")] public IGreeter? First { get; set; }

        [Inject("other")] public IGreeter? Other { get; set; }

        [Inject("missing")] public IGreeter? Missing { get; set; }

        [Inject] public KeyedOnlyService? WithoutKey { get; set; }
    }

    private sealed class RequiredUnregistered(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
        : TestBedWithDI<ServicesFixture>(testOutputHelper, fixture)
    {
        [Inject(Required = true)] public UnregisteredService? Service { get; set; }
    }

    private sealed class RequiredBroken(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
        : TestBedWithDI<ServicesFixture>(testOutputHelper, fixture)
    {
        [Inject(Required = true)] public ServiceWithMissingDependency? Service { get; set; }
    }

    private sealed class RequiredUnknownKey(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
        : TestBedWithDI<ServicesFixture>(testOutputHelper, fixture)
    {
        [Inject("missing", Required = true)] public IGreeter? Service { get; set; }
    }
}
