using Microsoft.CodeAnalysis;

namespace Xunit.Microsoft.DependencyInjection.Analyzers;

/// <summary>
/// The library types the analyzers look for, by metadata name: this assembly does not reference the library.
/// </summary>
internal static class TypeNames
{
    public const string InjectAttribute = "Xunit.Microsoft.DependencyInjection.Attributes.InjectAttribute";
    public const string EnableConstructorInjectionAttribute = "Xunit.Microsoft.DependencyInjection.Attributes.EnableConstructorInjectionAttribute";
    public const string TestBedFixture = "Xunit.Microsoft.DependencyInjection.Abstracts.TestBedFixture";
    public const string TestBedWithDI = "Xunit.Microsoft.DependencyInjection.Abstracts.TestBedWithDI`1";

    /// <summary>Tells whether <paramref name="type"/> is, or derives from, the possibly generic <paramref name="baseType"/>.</summary>
    public static bool IsOrDerivesFrom(this ITypeSymbol type, INamedTypeSymbol baseType)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, baseType))
            {
                return true;
            }
        }
        return false;
    }
}
