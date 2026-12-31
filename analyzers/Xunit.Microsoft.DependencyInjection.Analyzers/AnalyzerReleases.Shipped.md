; Shipped analyzer releases
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

## Release 11.1.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
XUDI1001 | Usage | Warning | [Inject] property without a setter, which always keeps its default value
XUDI1002 | Usage | Info | [Inject] in a class that does not derive from TestBedWithDI
XUDI1003 | Usage | Info | [Inject] on a property that is static, or has no setter but gets its value in another way
