using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Xunit.Microsoft.DependencyInjection.Analyzers;

/// <summary>
/// Suppresses <c>xUnit1041</c> ("fixture argument does not have a fixture source") on test class constructor
/// parameters in assemblies that turn constructor injection on, because the container supplies those parameters.
/// </summary>
/// <remarks>
/// The warning stays on parameters whose type derives from <c>TestBedFixture</c>: fixtures come from xUnit.net,
/// not from the container, so a fixture that is not declared is a real mistake.
/// Other mistakes are not recognized on purpose. A fixture of any other type looks like a service, and whether a class
/// has a <c>TestBedFixture</c> can depend on its collection and on extensions of xUnit.net. A test with such a mistake
/// fails with a message that explains it, but a warning on correct code would break builds.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ConstructorInjectionSuppressor : DiagnosticSuppressor
{
    private static readonly SuppressionDescriptor Rule = new(
        "XUDISPR01",
        "xUnit1041",
        "Constructor injection supplies this parameter from the container of the test class's fixture");

    /// <inheritdoc />
    public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions { get; } = ImmutableArray.Create(Rule);

    /// <inheritdoc />
    public override void ReportSuppressions(SuppressionAnalysisContext context)
    {
        var switchAttribute = context.Compilation.GetTypeByMetadataName(TypeNames.EnableConstructorInjectionAttribute);
        var fixtureBase = context.Compilation.GetTypeByMetadataName(TypeNames.TestBedFixture);
        if (switchAttribute is null || fixtureBase is null
            || !context.Compilation.Assembly.GetAttributes().Any(
                attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, switchAttribute)))
        {
            return;
        }

        foreach (var diagnostic in context.ReportedDiagnostics)
        {
            if (diagnostic.Location.SourceTree is { } tree
                && tree.GetRoot(context.CancellationToken).FindNode(diagnostic.Location.SourceSpan)
                    .FirstAncestorOrSelf<ParameterSyntax>() is { } syntax
                && context.GetSemanticModel(tree).GetDeclaredSymbol(syntax, context.CancellationToken) is IParameterSymbol parameter
                && !parameter.Type.IsOrDerivesFrom(fixtureBase))
            {
                context.ReportSuppression(Suppression.Create(Rule, diagnostic));
            }
        }
    }
}
