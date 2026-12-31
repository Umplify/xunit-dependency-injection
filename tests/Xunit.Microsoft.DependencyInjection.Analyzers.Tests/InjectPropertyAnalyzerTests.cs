namespace Xunit.Microsoft.DependencyInjection.Analyzers.Tests;

public class InjectPropertyAnalyzerTests
{
    /// <summary>The library sets all of these, so reporting any of them would be a false positive.</summary>
    [Theory]
    [InlineData("[Inject] public IService? Service { get; set; }")]
    [InlineData("[Inject] private IService? Service { get; set; }")]
    [InlineData("[Inject] public IService? Service { get; private set; }")]
    [InlineData("[Inject] public IService? Service { get; init; }")]
    [InlineData("[Inject(Required = true)] private IService Service { get; set; } = null!;")]
    [InlineData("[Inject(Required = true)] private IService? Service { get; set; }")]
    [InlineData("[Inject(\"key\")] protected virtual IService? Service { get; set; }")]
    [InlineData("private IService? _service; [Inject] public IService? Service { get => _service; set => _service = value; }")]
    [InlineData("private IService? _service; [Inject] public IService? Service { set => _service = value; }")]
    [InlineData("public IService? NotInjected { get; } public static IService? NotInjectedEither { get; set; }")]
    public Task PropertyTheLibrarySets_IsNotReported(string members) => VerifyAsync(TestClass(members));

    [Theory]
    [InlineData("[Inject] public IService? {|XUDI1001:Service|} { get; }")]
    [InlineData("[Inject(Required = true)] private IService? {|XUDI1001:Service|} { get; }")]
    [InlineData("[Inject(\"key\")] public IService {|XUDI1001:Service|} { get; } = null!;")]
    [InlineData("[Inject] public IService {|XUDI1001:Service|} { get; } = default!;")]
    [InlineData("[Inject] public IService {|XUDI1001:Service|} { get; } = (default(IService))!;")]
    [InlineData("[Inject] public IService? {|XUDI1001:Service|} { get; } public TestClass(AppFixture fixture, int value) : this(fixture) { if (Service is null) { } }")]
    public Task AutoPropertyWithoutSetter_IsAWarning(string members) => VerifyAsync(TestClass(members));

    /// <summary>
    /// The attribute does nothing here either, but the property can have a value, so the test may well be correct.
    /// These must not break a build that treats warnings as errors.
    /// </summary>
    [Theory]
    [InlineData("[Inject] public IService {|XUDI1003:Service|} { get; } = new Service();")]
    [InlineData("[Inject] public IService {|XUDI1003:Service|} => GetService<IService>()!;")]
    [InlineData("[Inject] public IService {|XUDI1003:Service|} { get { return GetService<IService>()!; } }")]
    [InlineData("[Inject] public IService {|XUDI1003:Service|} { get => new Service(); }")]
    [InlineData("[Inject] public static IService? {|XUDI1003:Service|} { get; set; }")]
    [InlineData("[Inject] public static IService? {|XUDI1003:Service|} { get; }")]
    [InlineData("[Inject] public IService? {|XUDI1003:Service|} { get; } public TestClass(AppFixture fixture, int value) : this(fixture) { Service = new Service(); }")]
    [InlineData("[Inject] public IService? {|XUDI1003:Service|} { get; } public TestClass(AppFixture fixture, int value) : this(fixture) { this.Service ??= new Service(); }")]
    [InlineData("[Inject] public IService? {|XUDI1003:Service|} { get; } public TestClass(AppFixture fixture, int value) : this(fixture) { (Service, value) = (new Service(), 1); }")]
    public Task PropertyThatMayGetItsValueInAnotherWay_IsOnlyInformation(string members) => VerifyAsync(TestClass(members));

    [Fact]
    public Task AbstractPropertyWithoutSetter_IsOnlyInformation() => VerifyAsync("""
        public abstract class Base(AppFixture fixture) : TestBedWithDI<AppFixture>(fixture)
        {
            [Inject] protected abstract IService {|XUDI1003:Service|} { get; }
        }

        public class Derived(AppFixture fixture) : Base(fixture)
        {
            protected override IService Service => GetService<IService>()!;
        }
        """);

    /// <summary>A derived class can override the getter with one that returns a value.</summary>
    [Fact]
    public Task VirtualPropertyWithoutSetter_IsOnlyInformation() => VerifyAsync("""
        public class Base(AppFixture fixture) : TestBedWithDI<AppFixture>(fixture)
        {
            [Inject] protected virtual IService? {|XUDI1003:Service|} { get; }
        }

        public class Middle(AppFixture fixture) : Base(fixture)
        {
            [Inject] protected override IService? {|XUDI1003:Service|} { get; }
        }

        public class Derived(AppFixture fixture) : Middle(fixture)
        {
            protected override IService? Service => GetService<IService>();
        }
        """);

    [Fact]
    public Task SealedOverrideWithoutSetter_IsAWarning() => VerifyAsync("""
        public abstract class Base(AppFixture fixture) : TestBedWithDI<AppFixture>(fixture)
        {
            protected abstract IService? First { get; }
            protected abstract IService? Second { get; }
        }

        public class SealedProperty(AppFixture fixture) : Base(fixture)
        {
            [Inject] protected sealed override IService? {|XUDI1001:First|} { get; }
            protected override IService? Second => null;
        }

        public sealed class SealedClass(AppFixture fixture) : Base(fixture)
        {
            protected override IService? First => null;
            [Inject] protected override IService? {|XUDI1001:Second|} { get; }
        }
        """);

    /// <summary>The library skips the override, which has no setter, and the base declaration, which is not marked.</summary>
    [Fact]
    public Task GetterOverride_OfAnUnmarkedPropertyWithASetter_IsInformation() => VerifyAsync("""
        public class Base(AppFixture fixture) : TestBedWithDI<AppFixture>(fixture)
        {
            public virtual IService? Service { get; set; }
        }

        public class Derived(AppFixture fixture) : Base(fixture)
        {
            [Inject] public override IService? {|XUDI1003:Service|} { get => base.Service; }
        }
        """);

    [Fact]
    public Task GetterOverride_OfAPropertyWithASetter_IsNotReported() => VerifyAsync("""
        public class Base(AppFixture fixture) : TestBedWithDI<AppFixture>(fixture)
        {
            [Inject] public virtual IService? Service { get; set; }
        }

        public class Derived(AppFixture fixture) : Base(fixture)
        {
            [Inject] public override IService? Service { get => base.Service; }
        }
        """);

    [Fact]
    public Task PropertyOnAGenericBaseClass_IsReported() => VerifyAsync("""
        public abstract class Base<TFixture, TService>(TFixture fixture) : TestBedWithDI<TFixture>(fixture)
            where TFixture : TestBedFixture
            where TService : class
        {
            [Inject] protected TService? Injected { get; set; }
            [Inject] protected TService? {|XUDI1001:NotInjected|} { get; }
            [Inject] protected TService? {|XUDI1003:Assigned|} { get; }

            protected Base(TFixture fixture, TService assigned) : this(fixture) => Assigned = assigned;
        }
        """);

    /// <summary>Assignments in generated code count, although generated code itself is not reported on.</summary>
    [Fact]
    public Task PropertyAssignedInAGeneratedPart_IsOnlyInformation() => AnalyzerVerifier.VerifyAsync(
        [new InjectPropertyAnalyzer()],
        [
            ("TestClass.cs", """
                public partial class TestClass : TestBedWithDI<AppFixture>
                {
                    [Inject] public IService? {|XUDI1003:Service|} { get; }
                }
                """),
            ("TestClass.g.cs", """
                #nullable enable
                public partial class TestClass
                {
                    public TestClass(AppFixture fixture) : base(fixture) => Service = new Service();
                    [Inject] public IService? InGeneratedCode { get; }
                }
                """),
        ]);

    [Theory]
    [InlineData("public class TestClass(AppFixture fixture) : TestBed<AppFixture>(fixture)")]
    [InlineData("public class TestClass : AppFixture")]
    [InlineData("public class TestClass")]
    [InlineData("public interface ITestClass")]
    public Task ClassThatDoesNotDeriveFromTestBedWithDI_IsInformation(string declaration) => VerifyAsync($$"""
        {{declaration}}
        {
            [Inject] public IService? {|XUDI1002:Service|} { get; set; }
            [Inject] public IService? {|XUDI1002:WithoutSetter|} { get; }
        }
        """);

    [Fact]
    public Task IndirectlyDerivedAndNestedClasses_AreRecognized() => VerifyAsync("""
        public abstract class Base(AppFixture fixture) : TestBedWithDI<AppFixture>(fixture);

        public class Outer
        {
            public class Derived(AppFixture fixture) : Base(fixture)
            {
                [Inject] public IService? Service { get; set; }
            }
        }
        """);

    [Fact]
    public Task AnotherAttributeNamedInject_IsNotReported() => VerifyAsync("""
        namespace Other
        {
            public class InjectAttribute : Attribute;

            public class Component
            {
                [Other.Inject] public IService? Service { get; }
            }
        }
        """);

    /// <summary>
    /// New warnings reach users in minor releases. Only an injection that cannot work may get one.
    /// </summary>
    [Fact]
    public void OnlyThePropertyThatIsNeverSet_IsAWarning()
    {
        var severities = new InjectPropertyAnalyzer().SupportedDiagnostics.ToDictionary(rule => rule.Id, rule => rule.DefaultSeverity);

        Assert.Equal(DiagnosticSeverity.Warning, severities["XUDI1001"]);
        Assert.All(severities.Where(rule => rule.Key != "XUDI1001"), rule => Assert.Equal(DiagnosticSeverity.Info, rule.Value));
    }

    private static string TestClass(string members) => $$"""
        public class TestClass(AppFixture fixture) : TestBedWithDI<AppFixture>(fixture)
        {
            {{members}}
        }
        """;

    private static Task VerifyAsync(string source) => AnalyzerVerifier.VerifyAsync(new InjectPropertyAnalyzer(), "#nullable enable\n" + source);
}
