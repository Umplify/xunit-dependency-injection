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
    public void OptionalUnregisteredService_KeepsThePropertyInitialValue()
    {
        var bed = new UnresolvableProperties(testOutputHelper, fixture);

        Assert.Same(UnresolvableProperties.InitialValue, bed.Unregistered);
    }

    [Fact]
    public void OptionalServiceThatFailsToConstruct_IsLeftNull()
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
    public void Required_IsTheDefault()
    {
        Assert.True(new InjectAttribute().Required);
        Assert.True(new InjectAttribute("key").Required);
    }

    [Fact]
    public void RequiredUnregisteredService_ThrowsNamingThePropertyServiceAndFixture()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => new RequiredUnregistered(testOutputHelper, fixture));

        Assert.Contains("RequiredUnregistered.Service", exception.Message);
        Assert.Contains(nameof(UnregisteredService), exception.Message);
        Assert.Contains(nameof(ServicesFixture), exception.Message);
        Assert.Contains("set Required = false on [Inject]", exception.Message);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public void RequiredServiceWithoutAFixture_ThrowsSayingSo()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => new RequiredUnregistered(testOutputHelper, null!));

        Assert.Contains("RequiredUnregistered.Service: the test class was created without a fixture.", exception.Message);
    }

    [Fact]
    public void RequiredServiceThatFailsToConstruct_ThrowsWithTheCause()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => new RequiredBroken(testOutputHelper, fixture));

        Assert.Contains("RequiredBroken.Service", exception.Message);
        Assert.Contains("set Required = false on [Inject]", exception.Message);
        Assert.IsType<InvalidOperationException>(exception.InnerException);
    }

    [Fact]
    public void RequiredUnknownKey_ThrowsNamingTheKey()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => new RequiredUnknownKey(testOutputHelper, fixture));

        Assert.Contains("with key \"missing\"", exception.Message);
    }

    [Fact]
    public void PropertiesDeclaredOnABaseClass_AreInjectedRegardlessOfAccessibility()
    {
        var bed = new DerivedBed(testOutputHelper, fixture);

        Assert.IsType<Greeter>(bed.PublicOnBase);
        Assert.IsType<Greeter>(bed.PrivateSetterOnBase);
        Assert.IsType<Greeter>(bed.ReadPrivateOnBase());
        Assert.IsType<OtherGreeter>(bed.OnDerived);
    }

    [Fact]
    public void OverriddenProperty_IsInjectedOnceUsingTheMostDerivedAttribute()
    {
        var bed = new DerivedBed(testOutputHelper, fixture);

        Assert.IsType<OtherGreeter>(bed.Overridden);
        Assert.Equal(1, bed.OverriddenSetCount);
    }

    [Fact]
    public void RequiredPropertyWithPrivateSetterOnABaseClass_ThrowsWhenUnresolvable()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => new DerivedFromRequired(testOutputHelper, fixture));

        Assert.Contains("RequiredOnBase.Service", exception.Message);
    }

    private abstract class BaseBed(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
        : TestBedWithDI<ServicesFixture>(testOutputHelper, fixture)
    {
        [Inject] public IGreeter? PublicOnBase { get; set; }

        [Inject] public IGreeter? PrivateSetterOnBase { get; private set; }

        [Inject] private IGreeter? PrivateOnBase { get; set; }

        [Inject("first")] public virtual IGreeter? Overridden { get; set; }

        public IGreeter? ReadPrivateOnBase() => PrivateOnBase;
    }

    private sealed class DerivedBed(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
        : BaseBed(testOutputHelper, fixture)
    {
        private IGreeter? _overridden;

        [Inject("other")] public IGreeter? OnDerived { get; set; }

        public int OverriddenSetCount { get; private set; }

        [Inject("other")]
        public override IGreeter? Overridden
        {
            get => _overridden;
            set
            {
                _overridden = value;
                OverriddenSetCount++;
            }
        }
    }

    private abstract class RequiredOnBase(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
        : TestBedWithDI<ServicesFixture>(testOutputHelper, fixture)
    {
        [Inject] public UnregisteredService? Service { get; private set; }
    }

    private sealed class DerivedFromRequired(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
        : RequiredOnBase(testOutputHelper, fixture);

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
#pragma warning disable XUDI1001 // the mistake is what the test is about
        [Inject] public IGreeter? Greeter { get; }
#pragma warning restore XUDI1001
    }

    private sealed class UnresolvableProperties : TestBedWithDI<ServicesFixture>
    {
        public static readonly UnregisteredService InitialValue = new();

        public UnresolvableProperties(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
            : base(testOutputHelper, fixture)
        {
        }

        // A property initializer runs before the base constructor injects, so injection could overwrite it.
        [Inject(Required = false)] public UnregisteredService? Unregistered { get; set; } = InitialValue;

        [Inject(Required = false)] public ServiceWithMissingDependency? Broken { get; set; }
    }

    private sealed class KeyedProperties(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
        : TestBedWithDI<ServicesFixture>(testOutputHelper, fixture)
    {
        [Inject("first")] public IGreeter? First { get; set; }

        [Inject("other")] public IGreeter? Other { get; set; }

        [Inject("missing", Required = false)] public IGreeter? Missing { get; set; }

        [Inject(Required = false)] public KeyedOnlyService? WithoutKey { get; set; }
    }

    private sealed class RequiredUnregistered(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
        : TestBedWithDI<ServicesFixture>(testOutputHelper, fixture)
    {
        [Inject] public UnregisteredService? Service { get; set; }
    }

    private sealed class RequiredBroken(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
        : TestBedWithDI<ServicesFixture>(testOutputHelper, fixture)
    {
        [Inject(Required = true)] public ServiceWithMissingDependency? Service { get; set; }
    }

    private sealed class RequiredUnknownKey(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
        : TestBedWithDI<ServicesFixture>(testOutputHelper, fixture)
    {
        [Inject("missing")] public IGreeter? Service { get; set; }
    }
}
