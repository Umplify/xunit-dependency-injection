namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>
/// The package's analyzers report <c>[Inject]</c> where the library would ignore it (rules XUDI1001 to XUDI1003, see
/// DIAGNOSTICS.md). These are the forms they accept: an instance property with a setter of any accessibility, in a
/// class that derives from <see cref="TestBedWithDI{TFixture}"/>, directly or not. This project turns the rules into
/// errors, so it does not compile if one of them reports something here.
/// </summary>
public class InjectDiagnosticsTests(TestProjectFixture fixture) : InjectDiagnosticsTestsBase(fixture)
{
    [Inject(Required = true)]
    private ICalculator Calculator { get; set; } = null!;

    [Inject]
    public ISingletonService? Singleton { get; private set; }

    [Inject("Porsche")]
    internal ICarMaker? Porsche { get; init; }

    [Fact]
    public void PropertiesAcceptedByTheAnalyzersAreInjected()
    {
        Assert.NotNull(Calculator);
        Assert.NotNull(Singleton);
        Assert.NotNull(Porsche);
        Assert.NotNull(Transient);
    }
}

/// <summary>A shared base class can declare injected properties too.</summary>
public abstract class InjectDiagnosticsTestsBase(TestProjectFixture fixture) : TestBedWithDI<TestProjectFixture>(fixture)
{
    [Inject]
    protected ITransientService? Transient { get; private set; }
}
