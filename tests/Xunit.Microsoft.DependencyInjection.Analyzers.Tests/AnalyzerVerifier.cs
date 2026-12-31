using Microsoft.CodeAnalysis.CSharp.Testing;

namespace Xunit.Microsoft.DependencyInjection.Analyzers.Tests;

/// <summary>
/// Compiles a snippet against the library, xUnit.net and .NET as this test run loads them, and checks which
/// diagnostics the analyzers report. Expected diagnostics are marked as <c>{|ID:text|}</c> in the snippet.
/// </summary>
internal static class AnalyzerVerifier
{
    /// <summary>Types that the snippets use. Kept in a file of its own, so that line numbers in snippets stay simple.</summary>
    private const string CommonTypes = """
        global using System;
        global using Microsoft.Extensions.Configuration;
        global using Microsoft.Extensions.DependencyInjection;
        global using Xunit;
        global using Xunit.Microsoft.DependencyInjection.Abstracts;
        global using Xunit.Microsoft.DependencyInjection.Attributes;

        public interface IService { }
        public class Service : IService { }

        public class AppFixture : TestBedFixture
        {
            protected override void AddServices(IServiceCollection services, IConfiguration configuration) { }
        }
        """;

    public static Task VerifyAsync(DiagnosticAnalyzer analyzer, string source, params DiagnosticResult[] expected)
        => VerifyAsync([analyzer], [("Test.cs", source)], expected);

    public static Task VerifyAsync(
        DiagnosticAnalyzer[] analyzers, (string FileName, string Source)[] sources, params DiagnosticResult[] expected)
    {
        var test = new Test(analyzers);
        test.TestState.Sources.Add(("CommonTypes.cs", CommonTypes));
        foreach (var source in sources)
        {
            test.TestState.Sources.Add(source);
        }
        test.TestState.AdditionalReferences.AddRange(References);
        test.ExpectedDiagnostics.AddRange(expected);
        return test.RunAsync(TestContext.Current.CancellationToken);
    }

    // The assemblies of the running test: nothing has to be downloaded, and each target framework tests its own.
    private static readonly MetadataReference[] References =
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path))];

    private sealed class Test : CSharpAnalyzerTest<EmptyDiagnosticAnalyzer, DefaultVerifier>
    {
        private readonly DiagnosticAnalyzer[] _analyzers;

        public Test(DiagnosticAnalyzer[] analyzers)
        {
            _analyzers = analyzers;
            ReferenceAssemblies = new ReferenceAssemblies("none");
        }

        protected override IEnumerable<DiagnosticAnalyzer> GetDiagnosticAnalyzers() => _analyzers;
    }
}
