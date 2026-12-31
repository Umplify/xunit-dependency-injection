using Microsoft.CodeAnalysis;

namespace Xunit.Microsoft.DependencyInjection.Analyzers;

/// <summary>
/// The diagnostics this assembly reports. Each one is described in DIAGNOSTICS.md, which the help links point to.
/// </summary>
/// <remarks>
/// A rule is a warning only if the injection it reports is certain to fail and nothing else can supply the value,
/// because the analyzers reach existing users in minor releases and some of them treat warnings as errors.
/// XUDI0001, which only 12.x reported, and XUDI0002 belong to the library itself; analyzer rules start at XUDI1001.
/// </remarks>
internal static class Descriptors
{
    private const string Category = "Usage";

    public static readonly DiagnosticDescriptor InjectPropertyIsNeverSet = new(
        "XUDI1001",
        "[Inject] property has no setter",
        "'{0}' has no setter, so [Inject] skips it and it always keeps its default value",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "The library sets [Inject] properties through their setter, which can have any accessibility. A property without one is skipped, although it is required.",
        helpLinkUri: HelpLink("xudi1001"));

    public static readonly DiagnosticDescriptor InjectOutsideTestBedWithDI = new(
        "XUDI1002",
        "[Inject] is only processed in classes derived from TestBedWithDI",
        "[Inject] on '{0}' is ignored because '{1}' does not derive from TestBedWithDI<TFixture>",
        Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "Only TestBedWithDI<TFixture> sets [Inject] properties. TestBed<TFixture>, fixtures and plain classes ignore the attribute.",
        helpLinkUri: HelpLink("xudi1002"));

    public static readonly DiagnosticDescriptor InjectHasNoEffect = new(
        "XUDI1003",
        "[Inject] has no effect on this property",
        "[Inject] has no effect on '{0}' because {1}",
        Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "The library only sets instance properties that have a setter. This property may get its value in another way, so the attribute is at least redundant.",
        helpLinkUri: HelpLink("xudi1003"));

    private static string HelpLink(string anchor)
        => "https://umplify.github.io/xunit-dependency-injection/DIAGNOSTICS.html#" + anchor;
}
