[![Build Status](https://dev.azure.com/umplify/Grain/_apis/build/status/Xunit/xunit-dependency-injection-PR?branchName=refs%2Fpull%2F94%2Fmerge)](https://dev.azure.com/umplify/Grain/_build/latest?definitionId=18&branchName=refs%2Fpull%2F94%2Fmerge)
![Nuget](https://img.shields.io/nuget/v/Xunit.Microsoft.DependencyInjection)
![Nuget](https://img.shields.io/nuget/dt/Xunit.Microsoft.DependencyInjection)

# Xunit.Microsoft.DependencyInjection

This library brings Microsoft's dependency injection container to [xUnit.net](https://xunit.net/) tests. You register
services in a fixture class. Test classes get them through `[Inject]` properties or, as a preview, through their
constructor. It uses xUnit.net's own fixtures and does not replace its test framework.

The current version needs .NET 10 or .NET 11, and xUnit.net v3 4.x. [Other versions](#versions) support older ones.

## Installation

Add the package to an xUnit.net test project:

```bash
dotnet add package Xunit.Microsoft.DependencyInjection
```

Or in the project file, together with xUnit.net. An xUnit.net v3 test project is an executable:

```xml
<PropertyGroup>
  <OutputType>Exe</OutputType>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="xunit.v3" Version="4.0.0" />
  <PackageReference Include="Xunit.Microsoft.DependencyInjection" Version="11.2.0" />
</ItemGroup>
```

If your repository has not run xUnit.net v4 tests before, `dotnet test` also needs this in `global.json`
([why](https://github.com/Umplify/xunit-dependency-injection/blob/main/XUNIT_V4.md#microsoft-testing-platform-is-now-required)):

```json
{
  "test": {
    "runner": "Microsoft.Testing.Platform"
  }
}
```

## Quick start

Suppose you want to test this service:

```csharp
public interface IGreeter
{
    string Greet(string name);
}

public class Greeter : IGreeter
{
    public string Greet(string name) => $"Hello, {name}!";
}
```

Write a fixture that registers it, and a test class that names the fixture and declares what it needs:

```csharp
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Microsoft.DependencyInjection.Abstracts;
using Xunit.Microsoft.DependencyInjection.Attributes;

public class GreeterFixture : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton<IGreeter, Greeter>();
}

public class QuickStartTests(GreeterFixture fixture) : TestBedWithDI<GreeterFixture>(fixture)
{
    [Inject]
    private IGreeter Greeter { get; set; } = null!;

    [Fact]
    public void GreetsByName() => Assert.Equal("Hello, Ada!", Greeter.Greet("Ada"));
}
```

That is all. `dotnet test` runs it. What your services log appears in the output of the test.

## Constructor injection into test classes (preview)

A test class can also take services as constructor parameters, as any other class does. Turn this on once for the test
project:

```csharp
using Xunit.Microsoft.DependencyInjection.Attributes;

#pragma warning disable XUDI0002 // Constructor injection is a preview, so turning it on takes this one suppression.
[assembly: EnableConstructorInjection]
#pragma warning restore XUDI0002
```

The test class then needs no base class, only a fixture:

```csharp
public class QuickStartConstructorTests(IGreeter greeter) : IClassFixture<GreeterFixture>
{
    [Fact]
    public void GreetsByName() => Assert.Equal("Hello, Ada!", greeter.Greet("Ada"));
}
```

The fixture can also belong to a collection or to the whole assembly. xUnit.net still supplies fixtures and
`ITestOutputHelper`, and the container supplies the other parameters.

This is a preview: it may change in a minor release until it is declared stable. It does not support Native AOT.
[CONSTRUCTOR_INJECTION.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/CONSTRUCTOR_INJECTION.md#constructor-injection-into-test-classes-preview)
has the rules: what each parameter gets, which fixture supplies it, and the limitations.

## Contents

- [Comparison with Xunit.DependencyInjection](#comparison-with-xunitdependencyinjection)
- Guides: [property injection](#property-injection), [fixtures](#fixtures), [configuration and user secrets](#configuration-and-user-secrets),
  [a scope for each test](#a-scope-for-each-test), [theory data from services](#theory-data-from-services),
  [generic host](#testing-an-application-built-on-the-generic-host), [ASP.NET Core](#testing-an-aspnet-core-application),
  [test order](#running-tests-in-order), [xUnit.net v4](#running-your-tests-on-xunitnet-v4),
  [objects that are not registered](#creating-objects-with-constructor-injection)
- Migration: [from the locator pattern](#migrating-from-the-locator-pattern), [to 13.0](#migrating-to-130),
  [to 12.0](#migrating-to-120)
- Reference: [versions](#versions), [troubleshooting](#troubleshooting), [more documentation](#more-documentation)
- [Appendix: older APIs](#appendix-older-apis)

## Comparison with Xunit.DependencyInjection

[Xunit.DependencyInjection](https://github.com/pengweiqhca/Xunit.DependencyInjection) by pengweiqhca solves the same
problem in another way.

| | Xunit.Microsoft.DependencyInjection (this library) | Xunit.DependencyInjection |
| --- | --- | --- |
| Test framework | Keeps the one of xUnit.net | Replaces it with its own. This can be turned off for a project |
| Where services are registered | In a fixture class that the test class, its collection or the assembly names | In a `Startup` class, found by convention: nested in the test class, by namespace, or the default one of the project. `[Startup]` names one explicitly |
| Container | One for each test class. With constructor injection, a collection or the assembly can share one | One for each `Startup` class, shared by the test classes that use it. `[Startup(..., Shared = false)]` gives a test class its own |
| Scope for each test | Yes | Yes |
| Constructor injection into test classes | Preview, has to be turned on | Yes. It is the main feature |
| Other injection | `[Inject]` properties | `required` properties, parameters of test methods, constructors of fixtures |
| Asynchronous setup | `InitializeAsyncCore()` of the fixture. It runs before the container is built, so registrations can use its results | An `IHostedService`, which starts after the container is built |
| Configuration files | The fixture lists them | You add them to the host in `Startup` |
| User secrets | A method of the fixture to override, `AddUserSecrets` | No API of its own. You add them to the host in `Startup` |
| Theory data from services | `[ServiceData]` | `[MethodData]` |
| Logs in the test output | Built in | Package `Xunit.DependencyInjection.Logging` |
| Analyzers | Report `[Inject]` where it has no effect | Report mistakes in the `Startup` class |
| Generic host | Optional, with `TestBedHostFixture` | Always. Every container belongs to a host |
| ASP.NET Core | A fixture in a separate package, on `TestServer` | `TestServer` in `Startup`. A separate package for minimal APIs, on `TestServer` or Kestrel with a Unix socket |
| Frameworks | .NET 10 and .NET 11 | .NET 8 and later, .NET Framework 4.7.2 |

_Checked on 2026-12-31 against the README and the source of Xunit.DependencyInjection 12.0.1, and version 10.1.0 of its
package for minimal APIs. The column for this library describes version 12.0._

**What the other library does better.** Its constructor injection is stable, and test classes need neither a base class nor
a fixture. Services can also be injected into test methods and fixtures. It runs on more frameworks, and has a project
template and packages for FsCheck, xRetry and Xunit.StaFact.

**Why there is no `Startup` class here.** That is deliberate. The fixture is the single place for services, configuration,
secrets, logging and asynchronous setup, and the code always names it. You can see where the services of a test come from,
and nothing depends on names or namespaces. The price is some repetition, because test classes have to name their
fixture. Also, a container for each test class isolates the classes, but it is built, and the fixture initialized, once
for each of them. [Sharing expensive setup](https://github.com/Umplify/xunit-dependency-injection/blob/main/FIXTURES.md#sharing-setup-between-test-classes)
takes a collection or assembly fixture.

## Property injection

Derive the test class from `TestBedWithDI<TFixture>`, and mark the properties it needs with `[Inject]`. They are set before
the constructor of your class runs. They can have any accessibility, and can be declared in a base class.

```csharp
[Inject]
private ICalculator Calculator { get; set; } = null!;

[Inject("Porsche")]                       // a keyed service
private ICarMaker Porsche { get; set; } = null!;

[Inject(Required = false)]                // null if the service cannot be resolved
public IUnregisteredService? Service { get; set; }
```

If a service cannot be resolved, creating the test class fails with a message that names the property, the service and the
fixture. With `Required = false` the property keeps its initial value instead.

To get a service in the middle of a test, call `GetService<T>()`, `GetKeyedService<T>("key")` or `GetScopedService<T>()` of
`TestBedWithDI`. The first two use [the scope of the test](#a-scope-for-each-test), the third one a new scope for each call.

The constructor can also take the output helper and pass it to the base class. If it takes only the fixture, the base class
gets the output helper from `TestContext.Current`. Either way it is in the field `_testOutputHelper`.

Common mistakes:

- **`[Inject]` on a field.** The attribute applies to properties only, so this does not compile.
- **A get-only property.** The property needs a setter, for example `private set`. A property without one is skipped,
  although it is required (`XUDI1001`).
- **Deriving from `TestBed<TFixture>`.** Only `TestBedWithDI<TFixture>` processes `[Inject]`. With `TestBed<TFixture>` the
  attribute is ignored and the property is never set (`XUDI1002`).

The analyzers in the package report the last two while you type. See
[DIAGNOSTICS.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/DIAGNOSTICS.md).

## Fixtures

A fixture derives from `TestBedFixture` and implements `AddServices`. Everything else is optional. For example, override
`InitializeAsyncCore()` to start a database before the container is built, and `DisposeAsyncCore()` to stop it.

Each test class gets its own instance of the fixture, and so its own container and singletons. The container is built when
the first test needs it, and disposed after the last test of the class.

[FIXTURES.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/FIXTURES.md) describes all of it:
[the members to override](https://github.com/Umplify/xunit-dependency-injection/blob/main/FIXTURES.md#members-to-override),
[asynchronous setup](https://github.com/Umplify/xunit-dependency-injection/blob/main/FIXTURES.md#asynchronous-setup),
[cleanup](https://github.com/Umplify/xunit-dependency-injection/blob/main/FIXTURES.md#cleanup),
[sharing setup between test classes](https://github.com/Umplify/xunit-dependency-injection/blob/main/FIXTURES.md#sharing-setup-between-test-classes),
and [validating the container](https://github.com/Umplify/xunit-dependency-injection/blob/main/FIXTURES.md#validating-the-container).

### Logger options

The fixture sends logs to the output of the test that is running. Override `ConfigureOutputLogger` to choose the minimum
level and the format, or `AddLoggingProvider` to add another provider. See
[Logging](https://github.com/Umplify/xunit-dependency-injection/blob/main/FIXTURES.md#logging).

## Configuration and user secrets

The fixture passes an `IConfiguration` to `AddServices`. It contains the environment variables, and what you add by
overriding these methods:

```csharp
protected override IEnumerable<TestAppSettings> GetTestAppSettings()
{
    yield return new() { Filename = "appsettings.json", IsOptional = false };
}

protected override void AddUserSecrets(IConfigurationBuilder configurationBuilder)
    => configurationBuilder.AddUserSecrets<TestProjectFixture>();
```

Bind options in `AddServices` as in an application:

```csharp
services.Configure<Options>(config => configuration.GetSection("Options").Bind(config));
```

- **JSON files** have to be in the output folder: set *Copy to Output Directory* to *Copy if newer*. An entry whose
  `Filename` is null or empty is ignored.
- **User secrets** keep credentials out of the repository. Run `dotnet user-secrets init` in the test project once, then
  `dotnet user-secrets set "SecretValues:Secret1" "value"`. See the
  [documentation of the secret manager](https://learn.microsoft.com/aspnet/core/security/app-secrets).
- **Order.** The JSON files come first, then user secrets, then environment variables. Each overrides the ones before it.
  Before 12.0 the JSON files
  [overrode user secrets](https://github.com/Umplify/xunit-dependency-injection/blob/main/MIGRATION.md#user-secrets-override-json-files).
- **Other sources.** Add them in `AddUserSecrets`, or to the property `ConfigurationBuilder` in the constructor of the
  fixture. The latter come before the JSON files.

<a id="a-scope-for-each-test-preview"></a>

## A scope for each test

Each test has its own service scope. Everything injected into one test sees the same scoped instances, and the next test
gets new ones:

```csharp
public class PerTestScopeTests(PerTestScopeFixture fixture) : TestBedWithDI<PerTestScopeFixture>(fixture)
{
    [Inject]
    private DisposableScopedService Service { get; set; } = null!;

    [Fact]
    public void AllServicesOfATestComeFromTheSameScope()
    {
        Assert.Same(Service, GetService<DisposableScopedService>());

        // Still asks for a new scope, for example to check with a fresh DbContext what another one has saved.
        Assert.NotSame(Service, GetScopedService<DisposableScopedService>());
    }
}
```

| Resolved through | By default | With `UsePerTestScope => false` in the fixture |
| ---------------- | ---------- | ---------------------------------------------- |
| `[Inject]`, and `GetService<T>()`, `GetKeyedService<T>()` and `ResolveService()` of `TestBedWithDI` | The scope of the test | The root container |
| Constructor parameters of the test class, and then all of the above | The scope of the test | The scope of the test |
| `GetScopedService<T>()` | A new scope for each call | A new scope for each call |
| Any other method called on the fixture, such as `_fixture.GetService<T>()` | The root container, which refuses scoped services | The root container, which provides them |

- Each row of a theory is a test of its own.
- The scope is disposed after the test class, so the test class can still use its services for cleanup. A service that
  fails to dispose fails the test. The scopes of `GetScopedService<T>()` are disposed at the same time.
- If a test times out, xUnit.net abandons it while it is still running, and its scope is disposed at that point.
- If you construct a fixture yourself, its scopes are disposed with it.
- Xunit.StaFact reports only the end of a test case, so the scope of such a test is disposed then. Usually that is the
  same, but rows of a theory that are not listed before the run share a test case, and their scopes are disposed together.

Before 12.0 tests shared the scoped services of the fixture. A fixture can
[go back to that](https://github.com/Umplify/xunit-dependency-injection/blob/main/MIGRATION.md#each-test-has-its-own-scope).

## Theory data from services

`[ServiceData]` supplies the rows of a theory from a static method that takes services as parameters, for example a
repository, or options bound to your configuration:

```csharp
public class ServiceDataTests(TestProjectFixture fixture) : TestBedWithDI<TestProjectFixture>(fixture)
{
    [Inject]
    private ICalculator Calculator { get; set; } = null!;

    public static IEnumerable<TheoryDataRow<int, int, int>> Sums(IOptions<Options> options)
    {
        var rate = options.Value.Rate;
        yield return new(1, 2, rate * 3);
        yield return new(10, 20, rate * 30) { TestDisplayName = "Larger numbers" };
    }

    [Theory]
    [ServiceData(nameof(Sums))]
    public async Task RowsDependOnConfiguration(int x, int y, int expected)
        => Assert.Equal(expected, await Calculator.AddAsync(x, y));
}
```

**The rows are not listed before the run.** They need a fixture, and xUnit.net creates fixtures only when it runs tests.
Test Explorer and `--list-tests` therefore show the whole theory as one test, together with the rows of its other data
attributes, and you cannot select a single row. Once it has run, each row has its own result.

- **Method.** It must be static and not generic. It can be non-public or inherited from a base class. It returns
  `IEnumerable<T>` or `IAsyncEnumerable<T>`, or a `Task` or `ValueTask` with one of them. A row is an `object[]`, a
  `TheoryDataRow` or a tuple.
- **Parameters.** Constants in the attribute, as in `[ServiceData(nameof(Rows), "EUR")]`, are for the first parameters.
  Each other parameter gets a fixture or a service, which can be keyed, or its default value. If there is none of these,
  the theory fails with a message that names the method, the parameter and the fixture. `ITestOutputHelper` is not
  available, because no test is running yet.
- **Fixture.** [The same one](https://github.com/Umplify/xunit-dependency-injection/blob/main/CONSTRUCTOR_INJECTION.md#which-fixture-supplies-the-services)
  as for constructor injection, which does not have to be turned on.
- **Lifetime.** The services come from a new scope for each attribute, which is disposed when all tests of the theory have
  finished. Rows can therefore contain services, but those are shared by the rows, and scoped ones are not the instances
  that the test itself gets.
- **Disposable values in rows.** As for any theory, xUnit.net also disposes these itself, after the whole run. A service
  in a row can therefore be disposed twice.

`Skip`, `Timeout`, `TestDisplayName` and the other properties of xUnit.net's data attributes work as usual. The method is
called even if `Skip` is set on the attribute. Set it on `[Theory]` to avoid that. It is also called for explicit theories
that do not run.

## Testing an application built on the generic host

Derive the fixture from `TestBedHostFixture` to build an `IHost` with the defaults of `Host.CreateApplicationBuilder`. Tests
then get the environment, the configuration and the running hosted services of the application:

```csharp
public class CatalogHostFixture : TestBedHostFixture
{
    // The same call as in the application's Program.cs.
    protected override void ConfigureHost(IHostApplicationBuilder builder) => builder.AddCatalog();

    // Runs afterwards, so what is registered here replaces what the application registers.
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddScoped<IScopedService, ScopedService>();
}
```

You can use it wherever a `TestBedFixture` can be used. `Host` returns the `IHost`. The hosted services start before the
first test and stop with the fixture. The environment is `Development` unless you override `EnvironmentName`.

[HOST_FIXTURES.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/HOST_FIXTURES.md#generic-host) describes
the order of events, the configuration sources, the differences from the application, and the limits.

## Testing an ASP.NET Core application

The fixture for this is in a package of its own, so that other test projects do not depend on ASP.NET Core:

```bash
dotnet add package Xunit.Microsoft.DependencyInjection.AspNetCore
```

It runs the application in memory, with `WebApplicationFactory<TProgram>`:

```csharp
public class ExampleWebAppFixture : TestBedWebApplicationFixture<Program>
{
    // Runs after the registrations in Program.cs, so what is registered here replaces them.
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton<IExchangeRates, FakeExchangeRates>();
}
```

You can use it wherever a `TestBedFixture` can be used. Tests send requests with `_fixture.CreateClient()`. The container of
the fixture is the one of the application, so `[Inject]` returns the same `FakeExchangeRates` that the endpoints use. What
the application logs during a request is in the output of the test that sent it.

[HOST_FIXTURES.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/HOST_FIXTURES.md#aspnet-core) describes the
members of the fixture, how to refer to `Program`, the order in which things start and stop, the configuration, and the limits.

## Creating objects with constructor injection

To create an object whose class is not registered, use `ActivatorUtilities` of Microsoft.Extensions.DependencyInjection
with a scope of the fixture. The constructor gets its parameters from the scope, and from the arguments you pass:

```csharp
await using var scope = _fixture.GetAsyncScope();
var report = ActivatorUtilities.CreateInstance<CalculationReport>(scope.ServiceProvider, "test-data", _testOutputHelper);
```

See [CONSTRUCTOR_INJECTION.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/CONSTRUCTOR_INJECTION.md#creating-service-objects-with-constructor-injection)
for the details, such as keyed services.

## Running tests in order

`TestPriorityOrderer` runs the methods of a class by the number in `[TestOrder]`, and by name if the numbers are equal. A
method without the attribute has the number 0. This works in every test class, with or without a base class of this library:

```csharp
[TestMethodOrderer(typeof(TestPriorityOrderer))]
public class UnitTests
{
    [Fact, TestOrder(1)]
    public void Test1()
        => Assert.Equal(1, 1);

    [Fact, TestOrder(2)]
    public void Test2()
        => Assert.NotEqual(1, 0);
}
```

- The orderer is in the namespace `Xunit.Microsoft.DependencyInjection.TestsOrder`. The generic form
  `[TestMethodOrderer<TestPriorityOrderer>]` works too.
- Use `TestMethodOrderer`, not `TestCaseOrderer`. From version 4 on, xUnit.net uses the latter only to order the cases of
  one method, for example the rows of a theory. The methods of the class then run in the default order. This needs version
  10.2 or later of this library.
- The form with strings, `[TestCaseOrderer("Type.Full.Name", "AssemblyName")]`, was removed in xUnit.net v3.
- The order only holds while the tests do not run at the same time. See
  [full test parallelization](https://github.com/Umplify/xunit-dependency-injection/blob/main/XUNIT_V4.md#full-test-parallelization).

## Running your tests on xUnit.net v4

Version 4 of xUnit.net runs on Microsoft Testing Platform, can run all tests of an assembly in parallel, and tells fixtures
when tests start and finish.
[XUNIT_V4.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/XUNIT_V4.md) describes what this means for tests
that use this library: the setting in `global.json`, the switches of `dotnet test` in CI, and what is safe in parallel.

## Migrating from the locator pattern

In older test classes each test asks the fixture for its services, with `_fixture.GetService<T>()`. With
`[Inject]` or constructor injection the class declares them once, and scoped services belong to the test. You can change
one class at a time, and a class can use both.
[MIGRATION.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/MIGRATION.md#from-the-locator-pattern-to-injection)
shows the steps, and what behaves differently afterwards.

## Migrating to 13.0

Version 13.0 removes the APIs that 12.0 [deprecated](#deprecated-apis). **Upgrade to 12.x first:** your code still compiles
there, and its warnings name the replacement of each API. When they are gone, 13.0 needs no more changes.

| Removed | Use instead |
| ------- | ----------- |
| `_fixture.GetServiceProvider(_testOutputHelper)` | `_fixture.GetServiceProvider()` |
| `_fixture.GetService<T>(_testOutputHelper)` | `_fixture.GetService<T>()` |
| `_fixture.GetKeyedService<T>("key", _testOutputHelper)` | `_fixture.GetKeyedService<T>("key")` |
| `_fixture.GetScopedService<T>(_testOutputHelper)` | `_fixture.GetScopedService<T>()` |
| `_fixture.GetAsyncScope(_testOutputHelper)` | `_fixture.GetAsyncScope()` |
| `TestBedFactoryFixture` | [`TestBedFixture` and `ActivatorUtilities`](#replacing-testbedfactoryfixture) |

What you see if your code still uses them:

- The compiler reports `CS1501` for the methods, and `CS0246` for `TestBedFactoryFixture`.
- A test library that was compiled against 12.x or earlier fails when the tests run, with a `MissingMethodException` or a
  `TypeLoadException`. Change it in the same way, and compile it against 13.0.

Logs still go to the output of the running test. The constructors of `TestBed` and `TestBedWithDI` that take an output helper
stay. [MIGRATION.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/MIGRATION.md#to-130) has the
details.

### Replacing `TestBedFactoryFixture`

`TestBedFactoryFixture` created objects that are not registered, with `CreateTestInstance<T>()`. Derive the fixture from
`TestBedFixture`, and [use `ActivatorUtilities`](#creating-objects-with-constructor-injection). The two differ in some cases:
for example, `ActivatorUtilities` ignores `[FromKeyedService]`. Read
[the list of differences](https://github.com/Umplify/xunit-dependency-injection/blob/main/MIGRATION.md#replacing-testbedfactoryfixture)
before you change existing code.

## Migrating to 12.0

Version 12.0 changes four defaults and [deprecates some APIs](#deprecated-apis). It removes nothing, so your code still
compiles, unless you treat warnings as errors. But tests that relied on the old defaults can fail. Each default has its own
opt-out, which brings back what 11.x did.

| New default | What you may see | Opt-out |
| ----------- | ---------------- | ------- |
| [`[Inject]` is required](https://github.com/Umplify/xunit-dependency-injection/blob/main/MIGRATION.md#inject-is-required) | `Cannot inject required property ...` | `[Inject(Required = false)]` on the property |
| [Each test has its own scope](https://github.com/Umplify/xunit-dependency-injection/blob/main/MIGRATION.md#each-test-has-its-own-scope) | State from an earlier test is missing | `UsePerTestScope => false` in the fixture |
| [Scopes are validated](https://github.com/Umplify/xunit-dependency-injection/blob/main/MIGRATION.md#scopes-are-validated) | `Cannot resolve scoped service ... from root provider`, `Cannot consume scoped service ... from singleton ...` | `ValidateScopes = false` in the fixture |
| [User secrets override JSON files](https://github.com/Umplify/xunit-dependency-injection/blob/main/MIGRATION.md#user-secrets-override-json-files) | A setting has another value | `UseStandardConfigurationPrecedence => false` in the fixture |

The links lead to the symptoms, the fixes and the exact code of the opt-outs. To upgrade first and fix tests later, see
[keeping the old defaults for now](https://github.com/Umplify/xunit-dependency-injection/blob/main/MIGRATION.md#keeping-the-old-defaults-for-now).

### Deprecated APIs

Version 12.0 deprecated the methods of the fixture that take an `ITestOutputHelper`, and `TestBedFactoryFixture`. In 12.x they
still work, and the compiler reports warning `XUDI0001` where your code uses them.
[MIGRATION.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/MIGRATION.md#deprecated-apis)
describes how to silence only these warnings. [Version 13.0](#migrating-to-130) removes these APIs.

## Versions

xUnit.net:

* For **xUnit** packages use Xunit.Microsoft.DependencyInjection versions **up to** 9.0.5
* For **xUnit.v3 3.x** packages use Xunit.Microsoft.DependencyInjection versions **9.1.0 – 10.0.5**
* For **xUnit.v3 4.x** packages use Xunit.Microsoft.DependencyInjection version **10.1.0 or later**

.NET:

* For **.NET 10.0** use Xunit.Microsoft.DependencyInjection versions **10.x**, or **11.1.0 and later** (11.0.x supports .NET 11.0 only)
* For **.NET 11.0** use Xunit.Microsoft.DependencyInjection version **11.0.0 or later**

If you use an older version of this library, this is when things were added:

| From | Feature |
| ---- | ------- |
| 9.2.0 | `[Inject]` and `TestBedWithDI` |
| 10.1.0 | xUnit.net v4, `InitializeAsyncCore()`, a `DisposeAsyncCore()` that does not have to be overridden |
| 10.2.0 | Test classes that take only the fixture, fixture methods without an output helper, `Required`, `GetServiceProviderOptions()`, `UseStandardConfigurationPrecedence` |
| 11.1.0 | Constructor injection, `UsePerTestScope`, analyzers, `ConfigureOutputLogger`, `ITestContextAccessor` |
| 11.2.0 | `[ServiceData]`, `TestBedHostFixture`, the ASP.NET Core package, `GetScopedService<T>()` without an output helper |
| 12.0.0 | The [new defaults](#migrating-to-120) |
| 13.0.0 | Nothing. It [removes the deprecated APIs](#migrating-to-130) |

xUnit.net has a [migration guide from v2 to v3](https://xunit.net/docs/getting-started/v3/migration).

## Troubleshooting

**`dotnet test` fails with "Testing with VSTest target is no longer supported".** Add the `test` section to `global.json`, as
described under [Installation](#installation).

**`CS1501` or `CS0246` after upgrading to 13.0.** The deprecated APIs were removed. [Migrating to 13.0](#migrating-to-130) lists
what to use instead.

**Tests fail after upgrading to 12.0.** Four defaults have changed. [Migrating to 12.0](#migrating-to-120) lists the
symptoms and the opt-outs.

**`Cannot resolve scoped service ... from root provider`.** See
[Scopes are validated](https://github.com/Umplify/xunit-dependency-injection/blob/main/MIGRATION.md#scopes-are-validated).

**An `[Inject]` property is `null`.** See the common mistakes under [Property injection](#property-injection).

**`appsettings.json` is not found.** Set *Copy to Output Directory* to *Copy if newer*.

**Tests interfere with each other under `ParallelMode.All`.** All tests of a class share its singletons. Register state as
scoped, or do not run the class in parallel. See
[Full test parallelization](https://github.com/Umplify/xunit-dependency-injection/blob/main/XUNIT_V4.md#full-test-parallelization).

**Restore fails with `NU1605`.** Your project references an older version of a Microsoft.Extensions package than this library
needs. Raise or remove that reference. The packages that this library needs come with it.

## More documentation

- [Examples.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/Examples.md): a worked example for each
  feature, taken from the
  [examples project](https://github.com/Umplify/xunit-dependency-injection/tree/main/examples/Xunit.Microsoft.DependencyInjection.ExampleTests)
- [FIXTURES.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/FIXTURES.md): setup, cleanup, sharing,
  validation and logging
- [CONSTRUCTOR_INJECTION.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/CONSTRUCTOR_INJECTION.md): the
  rules of constructor injection, and creating objects that are not registered
- [HOST_FIXTURES.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/HOST_FIXTURES.md): the generic host and
  ASP.NET Core
- [MIGRATION.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/MIGRATION.md): from the locator pattern, to
  13.0, and to 12.0
- [XUNIT_V4.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/XUNIT_V4.md): Microsoft Testing Platform,
  parallel tests, lifecycle hooks
- [DIAGNOSTICS.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/DIAGNOSTICS.md): every analyzer rule
- [CHANGELOG.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/CHANGELOG.md): what changed in each version

Report bugs and request features in the [issues](https://github.com/Umplify/xunit-dependency-injection/issues).
[Digital Silo](https://digitalsilo.io/) uses this library for its unit and integration tests.

## Appendix: older APIs

### `TestBed` and the locator pattern

`TestBed<TFixture>` does not inject anything. Each test asks the fixture for what it needs:

```csharp
public class MinimalConstructorTestBedTests(TestProjectFixture fixture) : TestBed<TestProjectFixture>(fixture)
{
    [Fact]
    public async Task ResolvesThroughTheFixture()
    {
        var calculator = _fixture.GetService<ICalculator>()!;

        Assert.Equal(80, await calculator.AddAsync(5, 3));
    }
}
```

This is still supported. It has two disadvantages: a service that is
not registered is `null`, and the methods of the fixture use the root container, which refuses scoped services.
[FIXTURES.md](https://github.com/Umplify/xunit-dependency-injection/blob/main/FIXTURES.md#getting-services-from-the-fixture)
describes these methods. New test classes should [use injection](#migrating-from-the-locator-pattern).
