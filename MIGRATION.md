# Migrating

- [From the locator pattern to injection](#from-the-locator-pattern-to-injection)
- [To 13.0](#to-130)
  - [Replacing `TestBedFactoryFixture`](#replacing-testbedfactoryfixture)
- [To 12.0](#to-120)
  - [Deprecated APIs](#deprecated-apis)

## From the locator pattern to injection

With the locator pattern, each test asks the fixture for its services, as in this class (see `LocatorMigrationTests.cs` in
the examples project for all versions of it). If your calls pass an output helper too, [leave it out](#to-130) first:

```csharp
public class LocatorTests : TestBed<TestProjectFixture>
{
    public LocatorTests(ITestOutputHelper testOutputHelper, TestProjectFixture fixture)
        : base(testOutputHelper, fixture)
    {
    }

    [Fact]
    public async Task AddsAndMultipliesByTheRate()
    {
        var calculator = _fixture.GetService<ICalculator>()!;

        Assert.Equal(30, await calculator.AddAsync(1, 2)); // (1 + 2) * the Rate of 10 in appsettings.json
    }

    [Fact]
    public void FindsTheCarMaker()
    {
        var porsche = _fixture.GetKeyedService<ICarMaker>("Porsche")!;

        Assert.Equal("Porsche", porsche.Manufacturer);
    }
}
```

The fixture stays as it is. You can change one test class at a time.

### To `[Inject]`

1. Derive the class from `TestBedWithDI<TFixture>` instead of `TestBed<TFixture>`. `_fixture` and `_testOutputHelper` are
   still there, so all tests keep working. The fixture must derive from `TestBedFixture`.
2. Add an `[Inject]` property for each service, and use it in the tests instead of the call. Instead of a key, pass it to
   the attribute: `[Inject("Porsche")]`.
3. Remove the output helper from the constructor, unless you need the parameter. The base class gets it by itself.

```csharp
public class MigratedToInjectTests(TestProjectFixture fixture) : TestBedWithDI<TestProjectFixture>(fixture)
{
    [Inject]
    private ICalculator Calculator { get; set; } = null!;

    [Inject("Porsche")]
    private ICarMaker Porsche { get; set; } = null!;

    [Fact]
    public async Task AddsAndMultipliesByTheRate() => Assert.Equal(30, await Calculator.AddAsync(1, 2));

    [Fact]
    public void FindsTheCarMaker() => Assert.Equal("Porsche", Porsche.Manufacturer);
}
```

### To constructor injection

This is a preview, which you first
[turn on for the test project](README.md#constructor-injection-into-test-classes-preview). The class needs no base class then:

```csharp
public class MigratedToConstructorInjectionTests(ICalculator calculator, [FromKeyedServices("Porsche")] ICarMaker porsche)
    : IClassFixture<TestProjectFixture>
{
    [Fact]
    public async Task AddsAndMultipliesByTheRate() => Assert.Equal(30, await calculator.AddAsync(1, 2));

    [Fact]
    public void FindsTheCarMaker() => Assert.Equal("Porsche", porsche.Manufacturer);
}
```

If tests use the output helper, take `ITestOutputHelper` as another parameter. Cleanup in `Clear()` or `DisposeAsyncCore()`
belongs to `TestBed`: keep the base class for it, or implement `IDisposable` or `IAsyncDisposable`.

### What behaves differently

| | Methods of the fixture | `[Inject]` and constructor injection |
| --- | --- | --- |
| A service that is not registered | `null` | The test fails with a message that names the service and the fixture. If the test can do without it: `[Inject(Required = false)]`, or a default value for the constructor parameter |
| When services are created | When the test asks for them | Before each test, all that the class declares |
| Scoped services | `GetService<T>()` refuses them. `GetScopedService<T>()` returns another instance for each call | One instance for the whole test |
| Transient services | A new instance for each call | One instance for each property or parameter |
| Disposal of transient services | With the fixture | After the test |

If a test needs a second instance, or a service only after some preparation, call `GetService<T>()` or
`GetScopedService<T>()` of `TestBedWithDI` there. Both are still supported.

## To 13.0

Version 13.0 removes the APIs that 12.0 deprecated: the methods of the fixture that take an `ITestOutputHelper`, and
`TestBedFactoryFixture`. Nothing else changes.

**Upgrade to 12.x first.** Everything still compiles there, and warning [`XUDI0001`](DIAGNOSTICS.md#xudi0001) marks each use and
names its replacement. When the warnings are gone, 13.0 needs no more changes, with one exception: if a fixture with
`CreateTestInstance` comes from another project or package, search your code for the calls. If you skip 12.x, its
[new defaults](#to-120) apply too.

**Symptom.** The code no longer compiles:

| Error | Reason |
| ----- | ------ |
| `CS1501: No overload for method 'GetService' takes 1 arguments`, and the same for the other methods | The call passes an output helper |
| `CS0123: No overload for 'GetService' matches delegate ...` | The method is passed as a delegate that takes an output helper |
| `CS0246: The type or namespace name 'TestBedFactoryFixture' could not be found` | A fixture derives from the removed class. The compiler may report the other errors only after you have fixed this one |

A test library that was compiled against 12.x or earlier, for example one with shared fixtures from a package, fails when the
tests run: with a `MissingMethodException` if it calls one of the methods, or a `TypeLoadException` if it uses
`TestBedFactoryFixture`. Change that library in the same way, and compile it against 13.0.

**Fix.** Leave the output helper out:

| Before | After |
| ------ | ----- |
| `_fixture.GetServiceProvider(_testOutputHelper)` | `_fixture.GetServiceProvider()` |
| `_fixture.GetService<T>(_testOutputHelper)` | `_fixture.GetService<T>()` |
| `_fixture.GetKeyedService<T>("key", _testOutputHelper)` | `_fixture.GetKeyedService<T>("key")` |
| `_fixture.GetScopedService<T>(_testOutputHelper)` | `_fixture.GetScopedService<T>()` |
| `_fixture.GetAsyncScope(_testOutputHelper)` | `_fixture.GetAsyncScope()` |
| `TestBedFactoryFixture` | `TestBedFixture`, and [`ActivatorUtilities`](#replacing-testbedfactoryfixture) instead of `CreateTestInstance` |

The new overloads exist from 10.2, and `GetScopedService<T>()` from 11.2, so you can also make these changes before you
upgrade.

This does not change where logs go: to the output of the test that is running. The helper received only what was logged
while no test was running. If you passed one of your own to capture that, add an `OutputLoggerProvider` for it in
[`AddLoggingProvider(...)`](FIXTURES.md#using-another-logging-provider). It then receives what the tests log as well.

The constructors of `TestBed<TFixture>` and `TestBedWithDI<TFixture>` that take an output helper stay.

### Replacing `TestBedFactoryFixture`

Derive the fixture from `TestBedFixture`, and let `ActivatorUtilities` of Microsoft.Extensions.DependencyInjection create
the objects. You can do this before you upgrade, with any 12.x version:

```csharp
// Before, up to 12.x
public class MyTestFixture : TestBedFactoryFixture { /* ... */ }

var report = _fixture.CreateTestInstance<Report>(_testOutputHelper, "title");
```

```csharp
// After
public class MyTestFixture : TestBedFixture { /* ... */ }

await using var scope = _fixture.GetAsyncScope();
var report = ActivatorUtilities.CreateInstance<Report>(scope.ServiceProvider, "title");
```

`CreateTestInstance(type, ...)` becomes `ActivatorUtilities.CreateInstance(scope.ServiceProvider, type, ...)`. The scope
provides scoped services too. It disposes the services it has provided, so keep it as long as you use the object. It does
not dispose the object itself, and neither did `CreateTestInstance`.

Instead of `scope.ServiceProvider` you can pass:

- `GetService<IServiceProvider>()!` in a class derived from `TestBedWithDI`. This is the scope of the test, unless
  the fixture turns `UsePerTestScope` off. The object gets the same scoped services as the `[Inject]` properties, and there
  is no scope to dispose.
- `_fixture.GetServiceProvider()`, the root container, which `CreateTestInstance` used.

Both ways of creating an object choose the longest constructor that they have all parameters for, and the default value of an
optional parameter that is not registered. These are the differences. **Check classes with several constructors:** where the
table says that `CreateInstance` fails, it uses another public constructor without an error if one fits.

| Your code | `ActivatorUtilities.CreateInstance` | What to do |
| --------- | ----------------------------------- | ---------- |
| A parameter has `[FromKeyedService("key")]` | **Ignores the key.** It uses the service without a key if there is one, and fails otherwise | Use `[FromKeyedServices("key")]` of Microsoft.Extensions.DependencyInjection. `CreateTestInstance` of 12.x knows it too, so you can change this first |
| A parameter has `[FromKeyedServices(key)]` with a key that is not a string | Uses the key. `CreateTestInstance` ignored it | Nothing, but the object can get another service than before |
| The constructor is not public | `A suitable constructor ... could not be located` | Make the constructor public. The class can stay internal |
| The constructor takes `ITestOutputHelper` or the fixture | `Unable to resolve service`, or the default value of an optional parameter | Pass them as arguments: `CreateInstance<Report>(scope.ServiceProvider, _testOutputHelper, _fixture)` |
| An argument is `null` or not used, or two parameters share one | Fails with one of these messages. Two arguments of the same type go to two parameters, where `CreateTestInstance` used the first one for both | Pass one argument for each parameter that needs one |
| Two constructors with the same number of parameters can be used | `Multiple constructors ... were found` | Put `[ActivatorUtilitiesConstructor]` on one of them |
| A constructor has `[ActivatorUtilitiesConstructor]` | Always uses that one. `CreateTestInstance` ignored the attribute | Remove the attribute if you want the longest one |
| The constructor throws, or a registered service cannot be created | You get that exception. `CreateTestInstance` tried another constructor or a default value, or hid the reason | Fix the error, or expect that exception in the test |

If you pass no arguments, you can also register the class in `AddServices` and get it like any other service, for example
with `[Inject]` or `_fixture.GetScopedService<Report>()`. If you want services in the constructor of a test class, there is
[constructor injection](README.md#constructor-injection-into-test-classes-preview), which is still a preview.

## To 12.0

The README has [the table of the new defaults and their opt-outs](README.md#migrating-to-120). This section describes each of
them.

### Keeping the old defaults for now

To upgrade first and fix tests later, turn the last three of the new defaults off in a base class for your fixtures:

```csharp
public abstract class OldDefaultsFixture : TestBedFixture
{
    protected override bool UsePerTestScope => false;                     // also turns the validation of scopes off
    protected override bool UseStandardConfigurationPrecedence => false;
}
```

Fixtures derived from `TestBedHostFixture` or `TestBedWebApplicationFixture` already had the last three of the new defaults, so
only `[Inject]` changes for them.

One more change has no opt-out. If a fixture implements `INotifyTestLifecycleAsync` itself, some services from
`GetScopedService<T>()` lasted until the fixture was disposed. They are now
[disposed after the test case](XUNIT_V4.md#fixtures-can-hook-the-test-lifecycle).

### `[Inject]` is required

**Symptom.** Creating the test class fails, where the property used to stay `null`:

```
Cannot inject required property MyTests.Service: IMyService is not registered in MyTestFixture. If the test can do without it, set Required = false on [Inject].
```

**Fix.** Register the service in the fixture. If the message says that resolving it failed, the end of the message has the
reason, for example a dependency that is not registered.

**Opt-out.** `[Inject(Required = false)]`, or `[Inject("key", Required = false)]`, where the test handles `null`.

### Each test has its own scope

`[Inject]` properties and the `GetService<T>()`, `GetKeyedService<T>()` and `ResolveService()` of `TestBedWithDI` resolve
from [a scope that belongs to the test](README.md#a-scope-for-each-test). Scoped services keep working there without a change.

**Symptom.** State that one test leaves in a scoped service, such as rows in a `DbContext`, is gone in the next test of the
class. This is intended, and no error message can point to it: typically an ordered test fails because it does not find
what an earlier one has created. Scoped services, and transient ones that are disposable, are now disposed after each
test. A test that keeps one for later, for example in the fixture, gets an `ObjectDisposedException`.

**Fix.** Create the state in each test. If tests should share it, keep it in a singleton or in the fixture.

**Opt-out.** Let all tests of the fixture share its scoped services again. This also turns the validation of scopes off,
because the root container would otherwise refuse scoped services:

```csharp
protected override bool UsePerTestScope => false;
```

### Scopes are validated

The container refuses to resolve a scoped service where it would live as long as the fixture. In 11.x it did that silently.
A service that needs a scoped service, directly or not, is refused as well. `DbContext` and `IOptionsSnapshot<T>` are
scoped.

**Symptom.** An `InvalidOperationException`. The library adds to the message of the container what to do, and keeps the
original as the inner exception. In code that uses the `ServiceProvider` itself, for example
`_fixture.GetServiceProvider().GetService<T>()`, you see only the message of the container.

| Message of the container | Reason | Fix |
| ------------------------ | ------ | --- |
| `Cannot resolve scoped service 'X' from root provider`, or `Cannot resolve 'Y' from root provider because it requires scoped service 'X'` | Methods of the fixture, such as `_fixture.GetService<T>()`, use the root container | `_fixture.GetScopedService<T>()`, a scope from `_fixture.GetAsyncScope()` (for keyed services too), or `[Inject]` in a class derived from `TestBedWithDI` |
| The same, from `CreateTestInstance<T>()`, which 13.0 removed | It uses the root container too | Create the object with a scope instead, as in [Replacing `TestBedFactoryFixture`](#replacing-testbedfactoryfixture) |
| `Cannot consume scoped service 'X' from singleton 'Y'`, or one of the above if a singleton has a factory | A singleton keeps a scoped service | Register `Y` as scoped or `X` as a singleton, or let `Y` create a scope with `IServiceScopeFactory` |

`GetScopedService<T>()` creates a new scope for each call. To get several services that share one, use `GetAsyncScope()`.
`ResolveService()` and `[Inject(Required = false)]` still return `null` for every error; for this one, the output of the
test has the message.

Two things to check if you already chose options in 11.x. `base.GetServiceProviderOptions()` no longer returns `null`, so
an override such as `base.GetServiceProviderOptions() ?? new() { ValidateOnBuild = true }` has no effect any more. And if
`ValidateScopes` was on, `CreateTestInstance<T>()` used to try another constructor, or the default of an optional
parameter, instead of throwing.

**Opt-out.** Each test still has its own scope then:

```csharp
protected override ServiceProviderOptions? GetServiceProviderOptions() => new() { ValidateScopes = false };
```

### User secrets override JSON files

**Symptom.** No error, but a key that is both in user secrets and in a file from `GetTestAppSettings()` now has the value
from user secrets, as in an application. It can therefore differ between a developer's machine and the build server.
The same goes for anything else that an `AddUserSecrets(...)` override adds. Environment variables still override both.

**Fix.** Remove the key from user secrets, or set it in an environment variable.

**Opt-out.**

```csharp
protected override bool UseStandardConfigurationPrecedence => false;
```

### Deprecated APIs

Version 12.0 deprecated the methods of the fixture that take an `ITestOutputHelper`, and `TestBedFactoryFixture`. They work in
12.x as they did before, and [13.0 removes them](#to-130). That section has the replacement of each.

**Symptom.** The compiler reports warning [`XUDI0001`](DIAGNOSTICS.md#xudi0001) where your code uses them. If the project
sets `TreatWarningsAsErrors`, it is an error, and the build fails. For `TestBedFactoryFixture` the warning is where a
fixture derives from it, not at the calls of `CreateTestInstance`. If your fixture comes from another project or package,
search your code for those calls.

**Opt-out.** While you use 12.x, this silences only these warnings, in the project file or in `Directory.Build.props`:

```xml
<PropertyGroup>
  <NoWarn>$(NoWarn);XUDI0001</NoWarn>
</PropertyGroup>
```

To see them without failing a build that treats warnings as errors, use `WarningsNotAsErrors` instead of `NoWarn`.
