# Compile-time diagnostics

From 11.1.0 the package includes Roslyn analyzers. They run in every C# build and in the editor, need no setup, and
add no dependency to your project.

| ID | Severity | Reports |
|----|----------|---------|
| [XUDI1001](#xudi1001) | Warning | `[Inject]` on a property without a setter |
| [XUDI1002](#xudi1002) | Info | `[Inject]` in a class that does not derive from `TestBedWithDI<TFixture>` |
| [XUDI1003](#xudi1003) | Info | `[Inject]` that has no effect, on a property that may still work |
| [XUDI0001](#xudi0001) | Warning | Use of an API that was removed in 13.0. Reported by the compiler, in 12.x only |
| [XUDI0002](#xudi0002) | Error | Use of `[assembly: EnableConstructorInjection]`, which is a preview. Reported by the compiler |
| [XUDISPR01](#xudispr01) | Suppressor | Hides `xUnit1041` on parameters that constructor injection supplies |

A rule is a warning only if the injection cannot work and nothing else can supply the value. Info messages appear in the editor, but not in the
output of `dotnet build`, and never fail a build unless you raise their severity.

## Changing the severity

In `.editorconfig`, for a whole project or folder:

```ini
[*.cs]
dotnet_diagnostic.XUDI1001.severity = none      # turn a rule off
dotnet_diagnostic.XUDI1002.severity = warning   # or make it stricter
```

For one property:

```csharp
#pragma warning disable XUDI1001
[Inject] public ICalculator? Calculator { get; }
#pragma warning restore XUDI1001
```

The analyzers also run in projects that get the package indirectly, for example through a shared fixtures project.

<a id="xudi1001"></a>

## XUDI1001: `[Inject]` property has no setter

**Severity:** Warning

The library sets `[Inject]` properties through their setter. It skips a property without one, although
`[Inject]` is required, so this property is always `null`:

```csharp
[Inject] public ICalculator? Calculator { get; }   // XUDI1001
```

**Fix:** add a setter. Any accessibility works, and so does `init`:

```csharp
[Inject] public ICalculator? Calculator { get; private set; }
```

The rule reports only auto-properties that nothing else can give a value: they are not assigned in a constructor,
not initialized and not overridable. For other properties without a setter, see
[XUDI1003](#xudi1003).

<a id="xudi1002"></a>

## XUDI1002: `[Inject]` is only processed in classes derived from `TestBedWithDI`

**Severity:** Info

Only `TestBedWithDI<TFixture>` sets `[Inject]` properties. `TestBed<TFixture>`, fixtures and other classes ignore the
attribute:

```csharp
public class CalculatorTests(TestProjectFixture fixture) : TestBed<TestProjectFixture>(fixture)
{
    [Inject] private ICalculator? Calculator { get; set; }   // XUDI1002
}
```

**Fix:** derive from `TestBedWithDI<TFixture>`, or remove the attribute and call `_fixture.GetService<T>()`.

This is not a warning because your own code may read the attribute and set the property. If it does not, consider
raising the severity to `warning`.

<a id="xudi1003"></a>

## XUDI1003: `[Inject]` has no effect on this property

**Severity:** Info

The library sets only instance properties that have a setter. The attribute does nothing on these:

```csharp
[Inject] public static ICalculator? Shared { get; set; }                  // XUDI1003: static
[Inject] public ICalculator Calculator => GetService<ICalculator>()!;     // XUDI1003: no setter
```

This is not a warning because the property can still get its value in another way, as the second one does.

**Fix:** remove the attribute, or change the property to an instance property with a setter.

<a id="xudi0001"></a>

## XUDI0001: deprecated API

**Severity:** Warning, reported by the compiler. Only 12.x reports it.

Version 12.0 deprecated these APIs. They work in 12.x as they did before, and
[version 13.0 removes them](MIGRATION.md#to-130):

| Deprecated | Use instead |
|------------|-------------|
| `GetServiceProvider(ITestOutputHelper)` of the fixture | `GetServiceProvider()` |
| `GetService<T>(ITestOutputHelper)` of the fixture | `GetService<T>()` |
| `GetKeyedService<T>(string, ITestOutputHelper)` of the fixture | `GetKeyedService<T>(key)` |
| `GetScopedService<T>(ITestOutputHelper)` of the fixture | `GetScopedService<T>()` |
| `GetAsyncScope(ITestOutputHelper)` of the fixture | `GetAsyncScope()` |
| `TestBedFactoryFixture` | `TestBedFixture`, and `ActivatorUtilities.CreateInstance<T>(scope.ServiceProvider, ...)` with a scope from `GetAsyncScope()` |

**Fix:** leave the output helper out. Logs go to the output of the running test without it. `ActivatorUtilities` differs
from `CreateTestInstance` in some cases, for example it ignores `[FromKeyedService]`, so read
[Replacing `TestBedFactoryFixture`](MIGRATION.md#replacing-testbedfactoryfixture) first.

To silence only this warning for a project, for example because it sets `TreatWarningsAsErrors`:

```xml
<PropertyGroup>
  <NoWarn>$(NoWarn);XUDI0001</NoWarn>
</PropertyGroup>
```

To keep it as a warning in such a project, use `WarningsNotAsErrors` instead of `NoWarn`.

<a id="xudi0002"></a>

## XUDI0002: constructor injection into test classes is a preview

**Severity:** Error, reported by the compiler

[Constructor injection](README.md#constructor-injection-into-test-classes-preview) may change in a minor release until it is
declared stable, so its attribute is marked with .NET's `[Experimental]`. Suppress the diagnostic to accept that:

```csharp
#pragma warning disable XUDI0002
[assembly: EnableConstructorInjection]
#pragma warning restore XUDI0002
```

<a id="xudispr01"></a>

## XUDISPR01: suppresses `xUnit1041` for injected constructor parameters

xUnit.net's analyzer reports `xUnit1041` on a test class constructor parameter that has no fixture source. With
[constructor injection](README.md#constructor-injection-into-test-classes-preview), the container supplies such
parameters, so the warning is hidden. This applies only in an assembly with `[assembly: EnableConstructorInjection]`;
everywhere else the suppressor does nothing.

The warning stays on parameters whose type derives from `TestBedFixture`. The container does not supply fixtures, so
an undeclared one is a real mistake: declare it with `IClassFixture<T>`, a collection fixture or `AssemblyFixture`.

Two other mistakes cannot be told from correct code at compile time, so the warning is hidden for them too. The test
fails instead, with a message that names the parameter:

- An undeclared fixture of any other type looks like a service.
- A class may have no fixture derived from `TestBedFixture` at all, but its collection or an xUnit.net extension could
  provide one.

To see all `xUnit1041` warnings again, add `XUDISPR01` to `NoWarn` in the project file.
