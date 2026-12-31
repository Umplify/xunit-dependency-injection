using System.Reflection;

namespace Xunit.Microsoft.DependencyInjection.Analyzers.Tests;

/// <summary>
/// The suppressor against the real <c>xUnit1041</c>. If an update of xunit.analyzers changes the rule or where it
/// is reported, these tests fail.
/// </summary>
public class ConstructorInjectionSuppressorTests
{
    private const string TurnedOn = """
        #pragma warning disable XUDI0002 // The attribute is experimental.
        [assembly: Xunit.Microsoft.DependencyInjection.Attributes.EnableConstructorInjection]
        """;

    private const string TestClass = """
        [assembly: Xunit.AssemblyFixture(typeof(AppFixture))]

        public class TestClass(IService {|#0:service|}, AppFixture fixture, ITestOutputHelper output)
        {
            [Xunit.Fact] public void Test() { _ = (service, fixture, output); }
        }
        """;

    [Fact]
    public Task WhenConstructorInjectionIsOn_InjectedParameterIsSuppressed()
        => VerifyAsync([TurnedOn, TestClass], Warning(0).WithIsSuppressed(true));

    /// <summary>The feature is a preview, and the compiler makes every user acknowledge that.</summary>
    [Fact]
    public Task WhenThePreviewIsNotAcknowledged_TheCompilerReportsAnError() => VerifyAsync(
        ["[assembly: {|#0:Xunit.Microsoft.DependencyInjection.Attributes.EnableConstructorInjection|}]"],
        DiagnosticResult.CompilerError("XUDI0002").WithLocation(0));

    [Fact]
    public Task WhenTheAssemblyDoesNotTurnItOn_TheWarningStays()
        => VerifyAsync([TestClass], Warning(0).WithIsSuppressed(false));

    [Fact]
    public Task WhenAnUnrelatedAssemblyAttributeHasTheSameName_TheWarningStays() => VerifyAsync(
        [
            """
            [assembly: Other.EnableConstructorInjection]
            namespace Other { public class EnableConstructorInjectionAttribute : Attribute; }
            """,
            TestClass,
        ],
        Warning(0).WithIsSuppressed(false));

    /// <summary>The container does not supply fixtures, so an undeclared one is a real mistake.</summary>
    [Fact]
    public Task UndeclaredFixture_KeepsTheWarning() => VerifyAsync(
        [
            TurnedOn,
            """
            public class DerivedFixture : AppFixture;

            public class TestClass(AppFixture {|#0:direct|}, DerivedFixture {|#1:derived|}, TestBedFixture {|#2:itself|}, IService {|#3:service|})
            {
                [Xunit.Fact] public void Test() { _ = (direct, derived, itself, service); }
            }
            """,
        ],
        Warning(0).WithIsSuppressed(false),
        Warning(1).WithIsSuppressed(false),
        Warning(2).WithIsSuppressed(false),
        Warning(3).WithIsSuppressed(true));

    /// <summary>
    /// These are mistakes as well, and the test fails. But nothing tells such a fixture from a service, and a collection
    /// or an extension of xUnit.net can give the class a fixture that is not visible here. A warning on correct code would
    /// break builds that treat warnings as errors.
    /// </summary>
    [Fact]
    public Task MistakesThatCannotBeRecognizedReliably_AreSuppressedToo() => VerifyAsync(
        [
            TurnedOn,
            """
            public class PlainFixture;

            public class TakesAnUndeclaredPlainFixture(PlainFixture {|#0:fixture|}) : Xunit.IClassFixture<AppFixture>
            {
                [Xunit.Fact] public void Test() { _ = fixture; }
            }

            public class HasNoFixture(IService {|#1:service|})
            {
                [Xunit.Fact] public void Test() { _ = service; }
            }
            """,
        ],
        Warning(0).WithIsSuppressed(true),
        Warning(1).WithIsSuppressed(true));

    [Fact]
    public Task OrdinaryConstructorWithAttributedParameter_IsSuppressed() => VerifyAsync(
        [
            TurnedOn,
            """
            public class TestClass
            {
                public TestClass([FromKeyedServices("key")] System.Collections.Generic.IEnumerable<IService> {|#0:services|}) { }

                [Xunit.Fact] public void Test() { }
            }
            """,
        ],
        Warning(0).WithIsSuppressed(true));

    private static Task VerifyAsync(string[] sources, params DiagnosticResult[] expected) => AnalyzerVerifier.VerifyAsync(
        [CreateFixtureSourceAnalyzer(), new ConstructorInjectionSuppressor()],
        [.. sources.Select((source, index) => ($"Test{index}.cs", source))],
        expected);

    private static DiagnosticResult Warning(int location)
        => new DiagnosticResult("xUnit1041", DiagnosticSeverity.Warning).WithLocation(location);

    // The project file copies xunit.analyzers.dll next to the tests.
    private static DiagnosticAnalyzer CreateFixtureSourceAnalyzer()
        => Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "xunit.analyzers.dll")).GetExportedTypes()
            .Where(type => !type.IsAbstract && type.IsAssignableTo(typeof(DiagnosticAnalyzer)))
            .Select(type => (DiagnosticAnalyzer)Activator.CreateInstance(type)!)
            .Single(analyzer => analyzer.SupportedDiagnostics.Any(rule => rule.Id == "xUnit1041"));
}
