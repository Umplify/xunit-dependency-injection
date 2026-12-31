using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Xunit.Microsoft.DependencyInjection.Analyzers;

/// <summary>
/// Reports <c>[Inject]</c> on properties that the library never sets: properties without a setter, static
/// properties, and properties of classes that do not derive from <c>TestBedWithDI&lt;TFixture&gt;</c>.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class InjectPropertyAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Descriptors.InjectPropertyIsNeverSet,
        Descriptors.InjectOutsideTestBedWithDI,
        Descriptors.InjectHasNoEffect);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        // Generated code is analyzed, though never reported on: a generated part of a class can assign its properties.
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze);
        context.RegisterCompilationStartAction(start =>
        {
            var inject = start.Compilation.GetTypeByMetadataName(TypeNames.InjectAttribute);
            var testBedWithDI = start.Compilation.GetTypeByMetadataName(TypeNames.TestBedWithDI);
            if (inject is not null && testBedWithDI is not null)
            {
                start.RegisterSymbolStartAction(type => AnalyzeType(type, inject, testBedWithDI), SymbolKind.NamedType);
            }
        });
    }

    private static void AnalyzeType(SymbolStartAnalysisContext context, INamedTypeSymbol inject, INamedTypeSymbol testBedWithDI)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        var properties = type.GetMembers().OfType<IPropertySymbol>()
            .Where(property => IsMarked(property, inject))
            .ToImmutableArray();
        if (properties.IsEmpty)
        {
            return;
        }

        if (!type.IsOrDerivesFrom(testBedWithDI))
        {
            context.RegisterSymbolEndAction(end => ReportAll(end, properties, property => Diagnostic.Create(
                Descriptors.InjectOutsideTestBedWithDI, property.Locations[0], property.Name, type.Name)));
            return;
        }

        var ignored = properties.Where(property => property.IsStatic || !HasSetter(property, inject)).ToImmutableArray();
        if (ignored.IsEmpty)
        {
            return;
        }

        // Without a setter, a property can still get a value from its constructor.
        var assigned = new ConcurrentDictionary<ISymbol, bool>(SymbolEqualityComparer.Default);
        context.RegisterOperationAction(operation =>
        {
            var reference = (IPropertyReferenceOperation)operation.Operation;
            if (IsAssigned(reference))
            {
                assigned.TryAdd(reference.Property.OriginalDefinition, true);
            }
        }, OperationKind.PropertyReference);
        context.RegisterSymbolEndAction(end => ReportAll(end, ignored, property =>
            property.IsStatic
                ? Diagnostic.Create(Descriptors.InjectHasNoEffect, property.Locations[0], property.Name, "it is static")
                : !assigned.ContainsKey(property) && StartsWithDefaultValue(property, end)
                    ? Diagnostic.Create(Descriptors.InjectPropertyIsNeverSet, property.Locations[0], property.Name)
                    : Diagnostic.Create(Descriptors.InjectHasNoEffect, property.Locations[0], property.Name, "it has no setter")));
    }

    private static void ReportAll(
        SymbolAnalysisContext context, IEnumerable<IPropertySymbol> properties, System.Func<IPropertySymbol, Diagnostic> create)
    {
        foreach (var property in properties)
        {
            context.ReportDiagnostic(create(property));
        }
    }

    private static bool IsMarked(IPropertySymbol property, INamedTypeSymbol inject)
        => property.GetAttributes().Any(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, inject));

    /// <summary>
    /// Tells whether the library can set the property. An override may declare only the getter of a property whose
    /// base declaration has a setter, and the library then uses that one if it is marked too.
    /// </summary>
    private static bool HasSetter(IPropertySymbol property, INamedTypeSymbol inject)
    {
        for (var current = property; current is not null; current = current.OverriddenProperty)
        {
            if (current.SetMethod is not null && IsMarked(current, inject))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsAssigned(IPropertyReferenceOperation reference)
    {
        IOperation target = reference;
        while (target.Parent is ITupleOperation tuple)
        {
            target = tuple;
        }
        return target.Parent is IAssignmentOperation assignment && assignment.Target == target;
    }

    /// <summary>
    /// Tells whether the property is an auto-property that is not initialized to anything but its default value.
    /// Any other property (with a body, overridable, partial) can return something the analyzer does not know about.
    /// </summary>
    private static bool StartsWithDefaultValue(IPropertySymbol property, SymbolAnalysisContext context)
        => !CanBeOverridden(property)
            && !property.IsExtern
            && property.DeclaringSyntaxReferences.Length == 1
            && property.DeclaringSyntaxReferences[0].GetSyntax(context.CancellationToken) is PropertyDeclarationSyntax
            {
                ExpressionBody: null,
                AccessorList: { } accessors,
            } declaration
            && !declaration.Modifiers.Any(SyntaxKind.PartialKeyword)
            && accessors.Accessors.All(accessor => accessor is { Body: null, ExpressionBody: null })
            && (declaration.Initializer is null || IsDefaultValue(declaration.Initializer.Value));

    private static bool CanBeOverridden(IPropertySymbol property)
        => (property.IsVirtual || property.IsAbstract || property.IsOverride) && !property.IsSealed && !property.ContainingType.IsSealed;

    private static bool IsDefaultValue(ExpressionSyntax value) => value switch
    {
        PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } suppression => IsDefaultValue(suppression.Operand),
        ParenthesizedExpressionSyntax parenthesized => IsDefaultValue(parenthesized.Expression),
        DefaultExpressionSyntax => true,
        _ => value.IsKind(SyntaxKind.NullLiteralExpression) || value.IsKind(SyntaxKind.DefaultLiteralExpression),
    };
}
