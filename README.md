[![Build Status](https://dev.azure.com/umplify/Grain/_apis/build/status/Xunit/xunit-dependency-injection-PR?branchName=refs%2Fpull%2F94%2Fmerge)](https://dev.azure.com/umplify/Grain/_build/latest?definitionId=18&branchName=refs%2Fpull%2F94%2Fmerge)
![Nuget](https://img.shields.io/nuget/v/Xunit.Microsoft.DependencyInjection)
![Nuget](https://img.shields.io/nuget/dt/Xunit.Microsoft.DependencyInjection)

# Xunit Dependency Injection framework - .NET 10.0 and .NET 11.0

Xunit does not support any built-in dependency injection features, therefore developers have to come up with a solution to recruit their favourite dependency injection framework in their tests.

This library brings **Microsoft's dependency injection container** to Xunit by leveraging Xunit's fixture pattern and provides **four approaches** for dependency injection in your tests:

1. **🆕 Property Injection (Recommended)** - Clean, declarative syntax using `[Inject]` attributes on properties
2. **🧩 Constructor Injection (Preview)** - Take services as constructor parameters of the test class, from 11.1 ([how to turn it on](#constructor-injection-into-test-classes-preview))
3. **🔧 Traditional Fixture-Based** - Access services via `_fixture.GetService<T>()` (fully backward compatible)
4. **⚡ Object creation** - Create objects that are not registered, with constructor injection from the fixture's container ([how to](#creating-objects-with-constructor-injection))

## ✨ Key Features

- 🎯 **Multiple injection patterns** - Choose the approach that fits your team's style
- 🔑 **Keyed services support** - Full .NET keyed services integration
- ⚙️ **Configuration integration** - Support for `appsettings.json`, user secrets, and environment variables
- 🧪 **Service lifetime management** - Transient, Scoped, and Singleton services work as expected
- ♻️ **Async disposal support** - Container-managed `IAsyncDisposable` services are disposed asynchronously during fixture teardown
- 📦 **Microsoft.Extensions ecosystem** - Built on the same DI container used by ASP.NET Core
- 🔍 **Compile-time checks** - Analyzers in the package report `[Inject]` where it would be ignored (from 11.1, see [Compile-time diagnostics](DIAGNOSTICS.md))
- 🔓 **Parallel-safe fixtures** - A shared `TestBedFixture` builds exactly one container even under xUnit.net v4's `ParallelMode.All`
- 🪢 **xUnit.net v4 lifecycle hooks** - Fixtures can implement `INotifyTestClassLifecycleAsync` and friends for per-class setup
- 📋 **Theory data from services** - `[ServiceData]` reads the rows of a theory from a method that takes services (from 11.2, see [Theory data from services](#theory-data-from-services))
- ⚡ **Async fixture initialization** - Override `InitializeAsyncCore` for async setup that completes before the container is built
- 🏠 **Generic host fixture** - Run your application's host in tests, with its environments and hosted services ([from 11.2](#testing-an-application-built-on-the-generic-host))
- 🌐 **ASP.NET Core fixture** - Send requests to your application in memory, with its services injected into the tests ([separate package, from 11.2](#testing-an-aspnet-core-application))
- 🔄 **Gradual migration** - Adopt new features incrementally without breaking existing tests
- 🏗️ **Production-ready** - Used by [Digital Silo](https://digitalsilo.io/) and other production applications

## Important: xUnit versions

* For **xUnit** packages use Xunit.Microsoft.DependencyInjection versions **up to** 9.0.5
* For **xUnit.v3 3.x** packages use Xunit.Microsoft.DependencyInjection versions **9.1.0 – 10.0.5**
* For **xUnit.v3 4.x** packages use Xunit.Microsoft.DependencyInjection version **10.1.0 or later**

Also please check the [migration guide](https://xunit.net/docs/getting-started/v3/migration) from xUnit for test authors.

## Important: .NET versions

* For **.NET 10.0** use Xunit.Microsoft.DependencyInjection versions **10.x**, or **11.1.0 and later** (11.0.x supports .NET 11.0 only)
* For **.NET 11.0** use Xunit.Microsoft.DependencyInjection version **11.0.0 or later**

### Example on how to reference xunit.v3

```xml
<PackageReference Include="xunit.v3" Version="4.0.0" />
```

> ⚠️ **xUnit.net v4 requires Microsoft Testing Platform.** `dotnet test` no longer runs v4 test
> projects through VSTest on the .NET 10 SDK and later. See [Running your tests on xUnit.net v4](#running-your-tests-on-xunitnet-v4)
> for the one-time `global.json` change you need.

## Getting started

### Prerequisites

Before you begin, ensure you have:
- **.NET 10.0 SDK** or later installed on your development machine
- **Visual Studio 2022** or **Visual Studio Code** with C# extension
- Basic understanding of dependency injection concepts
- Familiarity with xUnit testing framework

### Nuget package

First add the following [nuget package](https://www.nuget.org/packages/Xunit.Microsoft.DependencyInjection/) to your Xunit test project:

#### Package Manager Console
```ps
Install-Package Xunit.Microsoft.DependencyInjection
```

#### .NET CLI
```bash
dotnet add package Xunit.Microsoft.DependencyInjection
```

#### PackageReference (in your .csproj file)
```xml
<PackageReference Include="Xunit.Microsoft.DependencyInjection" Version="11.2.0" />
```

**✨ That's it!** All required Microsoft.Extensions dependencies are now automatically included with the package, so you don't need to manually add them to your test project.

### Quick Start Example

Here's a minimal example to get you started quickly:

#### 1. Create a Test Fixture

```csharp
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Microsoft.DependencyInjection.Abstracts;

public class MyTestFixture : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration? configuration)
        => services
            .AddTransient<IMyService, MyService>()
            .AddScoped<IMyScopedService, MyScopedService>();

    protected override IEnumerable<TestAppSettings> GetTestAppSettings()
    {
        yield return new() { Filename = "appsettings.json", IsOptional = true };
    }
}
```

#### 2. Create Your Test Class (Property Injection - Recommended)

```csharp
using Xunit.Microsoft.DependencyInjection.Abstracts;
using Xunit.Microsoft.DependencyInjection.Attributes;

[Collection("Dependency Injection")]
public class MyTests(MyTestFixture fixture) : TestBedWithDI<MyTestFixture>(fixture)
{
    [Inject] private IMyService MyService { get; set; } = null!;
    [Inject] private IMyScopedService MyScopedService { get; set; } = null!;

    [Fact]
    public async Task TestMyService()
    {
        // Your services are automatically injected and ready to use
        var result = await MyService.DoSomethingAsync();
        Assert.NotNull(result);
    }
}
```

#### 3. Alternative: Traditional Fixture Approach

```csharp
[CollectionDefinition("Dependency Injection")]
public class MyTraditionalTests : TestBed<MyTestFixture>
{
    public MyTraditionalTests(ITestOutputHelper testOutputHelper, MyTestFixture fixture)
        : base(testOutputHelper, fixture) { }

    [Fact]
    public async Task TestMyService()
    {
        // Get services from the fixture
        var myService = _fixture.GetService<IMyService>()!;
        var result = await myService.DoSomethingAsync();
        Assert.NotNull(result);
    }
}
```

### Setup your fixture

The abstract class of `Xunit.Microsoft.DependencyInjection.Abstracts.TestBedFixture` contains the necessary functionalities to add services and configurations to Microsoft's dependency injection container. Your concrete test fixture class must derive from this abstract class and implement its single abstract method:

```csharp
protected abstract void AddServices(IServiceCollection services, IConfiguration? configuration);
```

Everything else is a virtual method with a sensible default, overridden only when needed:

```csharp
protected virtual IEnumerable<TestAppSettings> GetTestAppSettings();  // JSON files to load; default: none
protected virtual ValueTask InitializeAsyncCore();                    // async setup before the container is built; default: no-op
protected virtual ValueTask DisposeAsyncCore();                       // async cleanup of fixture-owned resources; default: no-op
protected virtual bool UseStandardConfigurationPrecedence { get; }    // json < user secrets < env; default: true (false before 12.0)
protected virtual ServiceProviderOptions? GetServiceProviderOptions(); // container validation; default: ValidateScopes = true (null before 12.0, and in TestBedHostFixture and TestBedWebApplicationFixture)
protected virtual bool UsePerTestScope { get; }                       // a service scope for each test; default: true (false before 12.0)
```

#### Validating the container

Override `GetServiceProviderOptions()` to choose the container's own checks. With `ValidateScopes`, which is
on by default from 12.0, resolving a scoped service from the root provider throws instead of silently creating
a long-lived instance; with `ValidateOnBuild`, missing dependencies are reported when the container is built.
The options you return replace the default ones, so set both:

```csharp
protected override ServiceProviderOptions? GetServiceProviderOptions()
    => new() { ValidateScopes = true, ValidateOnBuild = true };
```

With `ValidateScopes` on, methods of the fixture that use the root container, such as `_fixture.GetService<T>()`,
refuse scoped services. Use `_fixture.GetScopedService<T>()` or `_fixture.GetAsyncScope()` for those. `[Inject]` can
provide them, because each test has [its own scope](#a-scope-for-each-test). [Scopes are validated](#scopes-are-validated)
explains the errors and how to turn the check off. See `ScopeValidationTests.cs` and `ServiceProviderOptionsTests.cs` in
the examples project.

<a id="a-scope-for-each-test-preview"></a>

#### A scope for each test

From 12.0 each test has its own service scope by default. A fixture can turn that off, so that its tests share the scoped
services in its root container, as in 11.x:

```csharp
protected override bool UsePerTestScope => false;
```

| Resolved through | Default | With `UsePerTestScope => false` |
| ---------------- | ------- | ------------------------------- |
| `[Inject]`, and `GetService<T>()`, `GetKeyedService<T>()` and `ResolveService()` of `TestBedWithDI` | the test's scope | root container |
| `GetScopedService<T>()` | a new scope per call | a new scope per call |
| Any other method called on the fixture, such as `_fixture.GetService<T>()` | root container, which refuses scoped services | root container, which provides them |

Everything injected into one test sees the same scoped instances, and the next test gets new ones. Each row of a
theory is a test of its own. The scope is disposed after the test class has been disposed, so the test class can
still use its services for cleanup. A service that fails to dispose fails the test. If a test times out, xUnit.net
abandons it while it is still running, and its scope is disposed at that point. If you construct a fixture yourself,
its scopes are released when you dispose it.

Xunit.StaFact reports only the end of a test case, so the scope of such a test is disposed then. Usually that is the same,
but rows of a theory that are not listed before the run share a test case, and their scopes are disposed together.

A test class that uses [constructor injection](#constructor-injection-into-test-classes-preview) gets the test's
scope whatever `UsePerTestScope` says.

See `PerTestScopeTests.cs` in the examples project.

Use `DisposeAsyncCore()` to clean up fixture-owned resources (for example, files, sockets, or external clients created by the fixture). Service cleanup for dependencies resolved from the DI container is handled by the framework during async teardown.

`TestBedFixture` now ignores any `TestAppSettings` entries whose `Filename` is null or empty before calling `AddJsonFile`. That means you can safely return placeholder descriptors or rely only on environment variables; optional JSON files can simply leave `Filename` blank and the framework skips them automatically when building the configuration root.
 
`GetConfigurationFiles(...)` method returns a collection of the configuration files in your Xunit test project to the framework. `AddServices(...)` method must be used to wire up the implemented services.

#### Secret manager

[Secret manager](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets?view=aspnetcore-8.0&tabs=windows#how-the-secret-manager-tool-works) is a great tool to store credentials, API keys, and other secret information for development purposes. This library has started supporting user secrets from version 8.2.0 onwards. To utilize user secrets in your tests, simply override the `virtual` method below from the `TestBedFixture` class:

```csharp
protected override void AddUserSecrets(IConfigurationBuilder configurationBuilder); 
```

##### Which source wins

From 12.0 the fixture uses the standard .NET order by default: the JSON files from `GetTestAppSettings()`, then
user secrets, then environment variables. Each overrides the ones before it. Before 12.0 the JSON files
overrode user secrets. A fixture can go back to that order:

```csharp
protected override bool UseStandardConfigurationPrecedence => false;
```

See `ConfigurationPrecedenceTests.cs` in the examples project.

### Access the wired up services

There are two method that you can use to access the wired up service depending on your context:

```csharp
public T? GetScopedService<T>();   // without a parameter from 11.2
public T? GetService<T>();
```

`GetScopedService<T>` resolves from a new scope on every call. The scope is disposed when the test that made the
call has finished, after the test class's own cleanup, or with the fixture when no test was running. If you
construct a fixture yourself instead of letting xUnit.net create it, its scopes are released when you dispose it.
To release a service earlier, or to resolve several services from the same scope, use an async scope.

To access async scopes simply call the following method in the abstract fixture class:

```csharp
public AsyncServiceScope GetAsyncScope();
```

`GetServiceProvider()` returns the root container itself. Loggers created by the container write to the output of the
test that is running when they log.

These methods also have overloads that take an `ITestOutputHelper`. Those are [deprecated](#deprecated-apis) from 12.0.

### Accessing the keyed wired up services

You can call the following method to access the keyed already-wired up services:

```csharp
public T? GetKeyedService<T>([DisallowNull] string key);
```

## Constructor injection into test classes (preview)

From 11.1 a test class can take services as constructor parameters, as any other class does. It needs no base class.
Turn this on once for the test project:

```csharp
using Xunit;
using Xunit.Microsoft.DependencyInjection.Attributes;

#pragma warning disable XUDI0002 // Constructor injection is a preview
[assembly: EnableConstructorInjection]
#pragma warning restore XUDI0002

// Optional: supplies every test class that has no fixture of its own
[assembly: AssemblyFixture(typeof(MyTestFixture))]
```

```csharp
public class MyTests(IMyService myService, [FromKeyedServices("key")] IMyOtherService other, ITestOutputHelper output)
{
    [Fact]
    public async Task TestMyService() => Assert.NotNull(await myService.DoSomethingAsync());
}
```

xUnit.net still supplies fixtures and `ITestOutputHelper`; the container supplies the other parameters. If a service is
not registered, an optional parameter keeps its default. A required one fails the test, with a message that names the
parameter and the fixture.

- **Fixture.** The services come from the `TFixture` of `TestBed<TFixture>` or `TestBedWithDI<TFixture>`, or from the
  fixture that the constructor takes, or else from the nearest one: class, collection, then assembly.
- **Lifetime.** Each test has its own scope, which is disposed after the test class, as described in
  [A scope for each test](#a-scope-for-each-test). `[Inject]` properties and `GetService<T>()` of the same test
  class use that scope too.
- **Existing test classes** keep working, with one difference: an optional constructor parameter whose service is
  registered now gets that service instead of its default, and the test then uses its own scope. Projects without
  the attribute do not change.

This is a preview: it may change in a minor release until it is declared stable. It is tested with xunit.v3 4.0.0 and 4.0.4. It does not support
Native AOT. If another xUnit.net extension replaces `TypeActivator.Current` without calling the activator that was there
before, constructor injection is off, and tests fail because their constructor arguments are missing.

[CONSTRUCTOR_INJECTION.md](CONSTRUCTOR_INJECTION.md#constructor-injection-into-test-classes-preview) has the exact rules.
See `ConstructorInjectionTests.cs`, `ConstructorInjectionClassFixtureTests.cs` and
`ConstructorInjectionCollectionFixtureTests.cs` in the examples project.

## Theory data from services

From 11.2, `[ServiceData]` supplies the rows of a theory from a static method that takes services as parameters, for
example a seeded repository or options bound to your configuration:

```csharp
public class PriceTests(MyTestFixture fixture) : TestBedWithDI<MyTestFixture>(fixture)
{
    public static async IAsyncEnumerable<(string, decimal)> Prices(IProductRepository products)
    {
        await foreach (var product in products.GetAllAsync())
        {
            yield return (product.Name, product.Price);
        }
    }

    [Theory]
    [ServiceData(nameof(Prices))]
    public void PriceIsPositive(string name, decimal price) => Assert.True(price > 0, name);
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
- **Fixture.** The same one as for [constructor injection](#constructor-injection-into-test-classes-preview), which
  does not have to be turned on.
- **Lifetime.** The services come from a new scope for each attribute, which is disposed when all tests of the theory have
  finished. Rows can therefore contain services, but those are shared by the rows, and scoped ones are not the instances
  that the test itself gets.
- **Disposable values in rows.** As for any theory, xUnit.net also disposes these itself, after the whole run. A service
  in a row can therefore be disposed twice.

`Skip`, `Timeout`, `TestDisplayName` and the other properties of xUnit.net's data attributes work as usual. The method is
called even if `Skip` is set on the attribute; set it on `[Theory]` to avoid that. It is also called for explicit theories
that do not run. See `ServiceDataTests.cs` in the examples project.

<a id="constructor-dependency-injection"></a>

## Property injection

**Available from version 9.2.0 onward**: The library sets `[Inject]` properties on your test class while maintaining full backward compatibility with the existing fixture-based approach.

### Property Injection with TestBedWithDI (Recommended)

For cleaner test code, inherit from `TestBedWithDI<TFixture>` instead of `TestBed<TFixture>` and use the `[Inject]` attribute:

```csharp
public class PropertyInjectionTests : TestBedWithDI<TestProjectFixture>
{
    [Inject]
    public ICalculator? Calculator { get; set; }

    [Inject]
    public IOptions<Options>? Options { get; set; }

    public PropertyInjectionTests(ITestOutputHelper testOutputHelper, TestProjectFixture fixture)
        : base(testOutputHelper, fixture)
    {
        // The base constructor has already set the [Inject] properties here
    }

    [Fact]
    public async Task TestCalculatorThroughPropertyInjection()
    {
        // Arrange - dependencies are already injected via properties
        Assert.NotNull(Calculator);
        Assert.NotNull(Options);

        // Act
        var result = await Calculator.AddAsync(5, 3);

        // Assert
        var expected = Options.Value.Rate * (5 + 3);
        Assert.Equal(expected, result);
    }
}
```

From 10.2 the test class only needs to accept the fixture. The output helper is taken from
`TestContext.Current`, which xUnit.net sets before it creates the test class. The two-argument
constructor is still available:

```csharp
public class MinimalConstructorTests(TestProjectFixture fixture) : TestBedWithDI<TestProjectFixture>(fixture)
{
    [Inject]
    private ICalculator? Calculator { get; set; }

    [Fact]
    public void PropertiesAreInjected() => Assert.NotNull(Calculator);
}
```

`TestBed<TFixture>` has the same single-argument constructor.

### Required Properties

From 12.0, a test class with an `[Inject]` property whose service cannot be resolved fails when it is created, with a
message that names the property, the service and the fixture:

```
Cannot inject required property NeedsUnregisteredService.Service: IUnregisteredService is not registered in TestProjectFixture. If the test can do without it, set Required = false on [Inject].
```

If the test can do without the service, set `Required = false`. The property then keeps its initial value, normally
`null`, as it did by default before 12.0:

```csharp
[Inject(Required = false)]
private IUnregisteredService? Service { get; set; }
```

See `RequiredInjectionTests.cs` in the examples project.

### Keyed Services with Property Injection

Use the `[Inject("key")]` attribute for keyed services:

```csharp
public class PropertyInjectionTests : TestBedWithDI<TestProjectFixture>
{
    [Inject("Porsche")]
    internal ICarMaker? PorscheCarMaker { get; set; }

    [Inject("Toyota")]
    internal ICarMaker? ToyotaCarMaker { get; set; }

    [Fact]
    public void TestKeyedServicesThroughPropertyInjection()
    {
        Assert.NotNull(PorscheCarMaker);
        Assert.NotNull(ToyotaCarMaker);
        Assert.Equal("Porsche", PorscheCarMaker.Manufacturer);
        Assert.Equal("Toyota", ToyotaCarMaker.Manufacturer);
    }
}
```

### Convenience Methods

The `TestBedWithDI` class provides convenience methods:

```csharp
protected T? GetService<T>()
protected T? GetScopedService<T>()
protected T? GetKeyedService<T>(string key)
```

### Common mistakes

- **`[Inject]` on a field.** The attribute applies to properties only, so this does not compile.
- **A get-only property.** The property needs a setter (any accessibility, for example `private set`).
  A property without one is skipped, although it is required (`XUDI1001`).
- **Deriving from `TestBed<TFixture>`.** Only `TestBedWithDI<TFixture>` processes `[Inject]`. With
  `TestBed<TFixture>` the attribute is ignored and the property is never set (`XUDI1002`).

From 11.1 the package's analyzers report the last two while you type. See [Compile-time diagnostics](DIAGNOSTICS.md).

<a id="benefits-of-constructor-dependency-injection"></a>

### Benefits of property injection

- ✅ **Clean, declarative syntax** - Use `[Inject]` attribute on properties
- ✅ **No manual fixture calls** - Dependencies available immediately in test methods  
- ✅ **Full keyed services support** - Both regular and keyed services work seamlessly
- ✅ **Backward compatible** - All existing `TestBed<TFixture>` code continues to work unchanged
- ✅ **Gradual migration** - Adopt new approach incrementally without breaking existing tests

### Migration Guide

You can migrate existing tests gradually:

1. **Keep existing approach** - Continue using `TestBed<TFixture>` with fixture methods
2. **Hybrid approach** - Change to `TestBedWithDI<TFixture>` and use both `[Inject]` properties and fixture methods
3. **Full migration** - Use property injection for all dependencies for cleanest code

<a id="factory-pattern-experimental"></a>

### Creating objects with constructor injection

To create an object whose class is not registered, use `ActivatorUtilities` of Microsoft.Extensions.DependencyInjection
with a scope of the fixture. The constructor gets its parameters from the scope, and from the arguments you pass:

```csharp
await using var scope = _fixture.GetAsyncScope();
var report = ActivatorUtilities.CreateInstance<CalculationReport>(scope.ServiceProvider, "test-data", _testOutputHelper);
```

See `CreateInstanceTests.cs` in the examples project and
[CONSTRUCTOR_INJECTION.md](CONSTRUCTOR_INJECTION.md#creating-service-objects-with-constructor-injection). For services in
the constructor of a test class, use [constructor injection](#constructor-injection-into-test-classes-preview).
`TestBedFactoryFixture`, which did this before, is [deprecated](#deprecated-apis) from 12.0.

### Adding custom logging provider

Test developers can add their own desired logger provider by overriding ```AddLoggingProvider(...)``` virtual method defined in ```TestBedFixture``` class.

The logging provider that the fixture installs writes to the output of the test that is running when
a message is logged, even though the fixture builds its container only once, during the first test
that uses it. Before 10.2 every log went to that first test's output, so later tests showed no log
output. An `OutputLoggerProvider` or `OutputLogger` that you construct yourself writes to the helper
you give it.

When a message is logged with an exception, the exception and its stack trace follow the message. Before
11.1 only the message was written.

#### Logger options

From 11.1, override `ConfigureOutputLogger` to configure the built-in logger. Without it, the defaults
below apply.

```csharp
protected override void ConfigureOutputLogger(OutputLoggerOptions options)
{
    options.MinimumLevel = LogLevel.Warning;
    options.IncludeScopes = true;
    options.IncludeCategory = false;
    options.UseUtcTimestamp = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffK";
}
```

A line then looks like `Warning => order 42 => payment : declined :: 2026-12-31T09:30:00.000Z`.

| Option | Default | Effect |
|--------|---------|--------|
| `MinimumLevel` | `Trace` | Messages below it are not written; `None` turns output off |
| `IncludeScopes` | `false` | Writes active `BeginScope` scopes, outermost first |
| `IncludeCategory` | `true` | Writes the logger's category name |
| `UseUtcTimestamp` | `false` | Uses UTC instead of local time |
| `TimestampFormat` | `null` | A `DateTime` format string, applied with the invariant culture. `null` uses the current culture's general format. An invalid string throws `ArgumentException` |

The container's logging filters apply before these options, and their default minimum level is
`Information`. To see `Debug` or `Trace` messages, also lower that level:

```csharp
protected override ILoggingBuilder AddLoggingProvider(ILoggingBuilder loggingBuilder, ILoggerProvider loggerProvider)
    => base.AddLoggingProvider(loggingBuilder.SetMinimumLevel(LogLevel.Trace), loggerProvider);
```

#### Writing to the test output from your services

From 11.1, the fixture registers xUnit.net's `ITestContextAccessor`, so an application service can reach
the test that is running without any logging setup. A registration of your own takes its place.

```csharp
public class OutputWritingGateway(ITestContextAccessor testContextAccessor)
{
    public void Charge(string orderId)
        => testContextAccessor.Current.TestOutputHelper?.WriteLine($"charging {orderId}");
}
```

### Preparing Xunit test classes

Unless it uses [constructor injection](#constructor-injection-into-test-classes-preview), your Xunit test class must be derived from ```Xunit.Microsoft.DependencyInjection.Abstracts.TestBed<T>``` class where ```T``` should be your fixture class derived from ```TestBedFixture```.

Also, the test class should be decorated by the following attribute:

```csharp
[CollectionDefinition("Dependency Injection")]
```

#### Initializing fixtures asynchronously

`TestBedFixture` implements xUnit.net's `IAsyncLifetime`, so a fixture can perform asynchronous setup by
overriding `InitializeAsyncCore()`. xUnit.net awaits it once, after constructing the fixture and before the
first test that uses it runs. Because the service container is built lazily on first use, anything produced
during initialization is available to `AddServices`:

```csharp
public sealed class DatabaseFixture : TestBedFixture
{
    private PostgreSqlContainer _database = null!;

    protected override async ValueTask InitializeAsyncCore()
    {
        _database = new PostgreSqlBuilder().Build();
        await _database.StartAsync();                      // runs first
    }

    protected override void AddServices(IServiceCollection services, IConfiguration? configuration)
        => services.AddSingleton(
            new DbOptions(_database.GetConnectionString()));  // then this

    protected override ValueTask DisposeAsyncCore()
        => _database.DisposeAsync();
}
```

The container does not exist yet while `InitializeAsyncCore` runs, so services cannot be resolved from
within it - use it to prepare the inputs that `AddServices` registers. For a full working example, see
`AsyncInitTests` and `Fixtures/AsyncInitFixture.cs` in the examples project.

#### Clearing managed resources

To clean up what a test has created, override `Clear()` in the test class. This is an optional step:

```csharp
public class ClearTests(TestProjectFixture fixture) : TestBed<TestProjectFixture>(fixture)
{
    private readonly string _file = Path.GetTempFileName();

    // [Fact] methods that use _file

    protected override void Clear() => File.Delete(_file);
}
```

It runs once after each test. For asynchronous cleanup, override `DisposeAsyncCore()` in the test class, which runs
first. Every step runs even if another one throws, and an exception fails the test. See `ClearTests.cs` in the
examples project.

Before 11.1, `Clear()` and `Dispose(bool)` overrides of a test class were skipped. If you call `Clear()` yourself to
work around that, remove the call, or it runs twice.

#### Clearing managed resources asynchronously

`TestBedFixture` performs async teardown and disposes the DI `ServiceProvider` asynchronously. This ensures container-managed services implementing `IAsyncDisposable` are disposed correctly during fixture teardown.

If you need additional async cleanup for fixture-owned resources, override `DisposeAsyncCore()`.
As of 10.1.0 it is `virtual` with a no-op default, so fixtures with nothing to clean up no longer need an empty override:

```csharp
public sealed class MyTestFixture : TestBedFixture
{
    protected override ValueTask DisposeAsyncCore()
    {
        // Cleanup resources created/owned by the fixture itself.
        return ValueTask.CompletedTask;
    }
}
```

For a full working example, see `AsyncDisposableTests` and `AsyncDisposableFixture` in the examples project.

## Testing an application built on the generic host

From 11.2, derive a fixture from `TestBedHostFixture` instead of `TestBedFixture` to build an `IHost` with the defaults
of `Host.CreateApplicationBuilder`. Your tests then get the environment, the configuration and the running hosted
services that the application has:

```csharp
public class MyHostFixture : TestBedHostFixture
{
    // What the application does with its builder in Program.cs
    protected override void ConfigureHost(IHostApplicationBuilder builder) => builder.AddMyApplication();

    // Runs afterwards, so it can replace services of the application
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton<IPaymentGateway, FakePaymentGateway>();
}
```

Everything that takes a `TestBedFixture` takes this fixture too: `TestBed<TFixture>`, `TestBedWithDI<TFixture>` with
`[Inject]`, [constructor injection](#constructor-injection-into-test-classes-preview) and
[`[ServiceData]`](#theory-data-from-services). `Host` returns the `IHost`. See `HostFixtureTests.cs` in the examples
project.

**Order.** `InitializeAsyncCore()` runs first, then the host is built and its hosted services start, all before the first
test. On disposal the hosted services stop first, then `DisposeAsyncCore()` runs, then the container is disposed. To use
services before the first test, for example to seed a database, override `InitializeAsync()` and call the base method
first. If a hosted service fails to start, the tests fail with its exception, and what has started is stopped. If one
fails to stop, or a `BackgroundService` has failed in the meantime, xUnit.net reports that after the tests. A hosted
service has `HostOptions.ShutdownTimeout` (30 seconds by default) to stop. If it ignores that, disposal continues
5 seconds later with a `TimeoutException`.

**Environment.** It is `Development` unless you override `EnvironmentName`. In `Development` the host checks all
registrations when it builds the container, and does not resolve scoped services from the root container. Override
`GetServiceProviderOptions()` to change what is checked.

**Scopes.** As in other fixtures, [each test has its own scope](#a-scope-for-each-test) for `[Inject]` properties and the
`GetService<T>()` of `TestBedWithDI`. Methods called on the fixture itself, such as `_fixture.GetService<T>()`, use the
root container, which refuses scoped services in `Development`. Use `_fixture.GetScopedService<T>()` for those. If you
turn `UsePerTestScope` off, the host still validates scopes, unless `GetServiceProviderOptions()` returns other options.

**Configuration.** Each of these overrides the ones before it:

1. Sources added to `ConfigurationBuilder`, then environment variables that start with `DOTNET_`
2. `appsettings.json`, then `appsettings.{Environment}.json`, both optional and next to the test assembly
3. Further files from `GetTestAppSettings()`
4. What `AddUserSecrets(...)` adds
5. Environment variables
6. Sources that `ConfigureHost(...)` adds to `builder.Configuration`

**Differences from the application.** They keep a test independent of the machine it runs on:

- `DOTNET_ENVIRONMENT`, `DOTNET_CONTENTROOT` and `DOTNET_APPLICATIONNAME` have no effect. To follow the machine, return
  `Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? base.EnvironmentName` from `EnvironmentName`.
- User secrets are not loaded unless you override `AddUserSecrets`.
- Logs go to the output of the running test only, not to the console, the debugger or the Windows event log. A
  background loop of a hosted service belongs to no test, so its logs are not shown. Add a provider in `ConfigureHost`
  if you need them.
- The host does not handle Ctrl+C, so it still stops the test run.
- Configuration files are not reloaded when they change.

**Limits.** `UseStandardConfigurationPrecedence` is always `true` and cannot be overridden. The container must be the
default one: if `ConfigureHost` plugs in another, such as Autofac, the initialization fails with a message that says so.

## Testing an ASP.NET Core application

From 11.2, the package `Xunit.Microsoft.DependencyInjection.AspNetCore` has a fixture that runs an ASP.NET Core
application in memory, with `WebApplicationFactory<TProgram>`. It is a package of its own, so that other test projects do
not depend on ASP.NET Core:

```bash
dotnet add package Xunit.Microsoft.DependencyInjection.AspNetCore
```

It brings this package along, and needs exactly the same version of it. If your project references both, update them
together: other combinations fail when you restore or build.

```csharp
public class MyWebAppFixture : TestBedWebApplicationFixture<Program>
{
    // Runs after the registrations of the application, so it can replace them
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton<IPaymentGateway, FakePaymentGateway>();
}
```

The container of the fixture is the one of the application: `[Inject]` returns the same `FakePaymentGateway` that the
endpoints use. Everything that takes a `TestBedFixture` takes this fixture too, as with
[`TestBedHostFixture`](#testing-an-application-built-on-the-generic-host). See `WebApplicationFixtureTests.cs` in
[its examples project](https://github.com/Umplify/xunit-dependency-injection/tree/main/examples/Xunit.Microsoft.DependencyInjection.AspNetCore.ExampleTests).

| Member | Purpose |
| ------ | ------- |
| `CreateClient(options)` | An `HttpClient` for the application. It is disposed with the fixture |
| `Server` | The `TestServer`, for example for `CreateHandler()` with SignalR or gRPC, or `CreateWebSocketClient()` |
| `EnvironmentName` | Override to change the environment. Default: `Development` |
| `ConfigureWebHost(builder)` | Override for everything else that `IWebHostBuilder` can configure, such as `UseSetting` |

**Referring to `Program`.** From .NET 10 on, the SDK makes the `Program` class of an application with top-level statements
public, so there is nothing to do. If your application declares an internal `Program` class itself, choose one of these:

- Make the class public. With top-level statements, that is `public partial class Program;` at the end of `Program.cs`.
- Use any public class of the application instead of `Program`. It only tells which assembly to run.
- Add `<InternalsVisibleTo Include="MyApp.Tests" />` to the project of the application. The fixture must then be internal
  too, so a public test class cannot take it in its constructor. It can declare `IClassFixture<MyWebAppFixture>` and call
  `await TestContext.Current.GetFixture<MyWebAppFixture>()`, or use
  [constructor injection](#constructor-injection-into-test-classes-preview).

**Order.** `InitializeAsyncCore()` runs first, then the application starts with its hosted services. Its own
registrations come first, then those in `ConfigureWebHost`, then `AddServices`. On disposal, the clients are disposed and
the application stops first, then `DisposeAsyncCore()` runs, then the container is disposed. If the application does not
start, the tests fail with the exception of its `Program`, and what has started is released.

**Configuration.** The application keeps its own. The sources of the fixture (`ConfigurationBuilder`, then
`GetTestAppSettings()`, then `AddUserSecrets(...)`) come right before the environment variables. They override the default
files, such as `appsettings.json`, but not what `Program.cs` adds to its configuration itself. Sources that
`ConfigureWebHost` adds with `ConfigureAppConfiguration` override everything. All of them are added when the
application builds its host. For a value that `Program.cs` reads before that, such as
`builder.Configuration["ConnectionString"]`, call `builder.UseSetting("ConnectionString", "...")` in `ConfigureWebHost`.

**Logs.** They go to the output of the test that sent the request, also when tests run in parallel. What a background loop
or a timer of the application logs belongs to no test, or to the test whose request started it.

**Scopes.** As in other fixtures, [each test has its own scope](#a-scope-for-each-test). It is not the one of a request:
each request has its own, as always. The application decides whether scopes are validated, which it does in `Development`.
That applies also if you turn `UsePerTestScope` off, unless `GetServiceProviderOptions()` returns other options.

**Differences from `TestBedHostFixture`:**

- The configuration files are those of the application, in its project folder, and not those next to the test assembly.
- The user secrets of the application are loaded in `Development`, because the application does that itself. To keep them
  out, use another environment, such as `Testing`.
- Of the logging providers that the application registers, those for the console, the debugger, event tracing and the
  Windows event log are removed, and others stay. To get one of the four back, add it in `ConfigureWebHost`.
- `GetServiceProviderOptions()` is called before the application has a configuration, so do not use `Configuration` there.

Variables such as `ASPNETCORE_ENVIRONMENT`, `ASPNETCORE_CONTENTROOT` and their `DOTNET_` variants have no effect here
either.

**Limits.**

- The application must pass its arguments on, as in `WebApplication.CreateBuilder(args)`. Otherwise it does not know the
  environment of the fixture, and the initialization fails with a message that says so.
- The `Program` and the fixture both stop the host, as with `WebApplicationFactory` alone, so `StopAsync` of a hosted
  service can be called twice.
- The container must be the default one, and a logging library that replaces `ILoggerFactory`, such as Serilog with
  `UseSerilog()`, does not write to the test output.
- If the application registers an `IHostLifetime` of its own, its `Program` disposes the container as soon as the
  application stops. `DisposeAsyncCore()` cannot use services then.
- Hosted services cannot call `CreateClient()` while they start. The initialization fails with a message that says so.
- The application always runs on `TestServer`. Kestrel, which browser tests need, is not supported.
- Applications with a `CreateWebHostBuilder` method are not supported. `CreateHostBuilder` is.
- There is no `WithWebHostBuilder`, which would start a second application that the fixture does not know. Derive another
  fixture for another configuration.

## Migrating to 12.0

Version 12.0 changes four defaults and [deprecates some APIs](#deprecated-apis). Nothing was removed, so your code still
compiles, unless you treat warnings as errors. But tests that relied on the old defaults can fail. Each default has its own
opt-out, which brings back what 11.x did.

| New default | What you may see | Opt-out |
| ----------- | ---------------- | ------- |
| [`[Inject]` is required](#inject-is-required) | `Cannot inject required property ...` | `[Inject(Required = false)]` on the property |
| [Each test has its own scope](#each-test-has-its-own-scope) | State from an earlier test is missing | `UsePerTestScope => false` in the fixture |
| [Scopes are validated](#scopes-are-validated) | `Cannot resolve scoped service ... from root provider`, `Cannot consume scoped service ... from singleton ...` | `ValidateScopes = false` in the fixture |
| [User secrets override JSON files](#user-secrets-override-json-files) | A setting has another value | `UseStandardConfigurationPrecedence => false` in the fixture |

To upgrade first and fix later, turn the last three off in a base class for your fixtures:

```csharp
public abstract class MyFixtureBase : TestBedFixture
{
    protected override bool UsePerTestScope => false;                     // also turns the validation of scopes off
    protected override bool UseStandardConfigurationPrecedence => false;
}
```

Fixtures derived from `TestBedHostFixture` or `TestBedWebApplicationFixture` already had the last three, so of these only
`[Inject]` changes for them.

One more change has no opt-out. If a fixture implements `INotifyTestLifecycleAsync` itself, some services from
`GetScopedService<T>()` lasted until the fixture was disposed. They are now
[disposed after the test case](#fixtures-can-hook-the-test-lifecycle).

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
from [a scope that belongs to the test](#a-scope-for-each-test). Scoped services keep working there without a change.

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
| The same, from `CreateTestInstance<T>()` | It uses the root container too | Create the object with a scope instead, as in [Replacing `TestBedFactoryFixture`](#replacing-testbedfactoryfixture) |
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

The methods of the fixture that take an `ITestOutputHelper`, and `TestBedFactoryFixture`, still work as they did, but they
are planned to be removed in 13.0.

**Symptom.** The compiler reports warning [`XUDI0001`](DIAGNOSTICS.md#xudi0001) where your code uses them. If the project
sets `TreatWarningsAsErrors`, it is an error, and the build fails. For `TestBedFactoryFixture` the warning is where a
fixture derives from it, not at the calls of `CreateTestInstance`. If your fixture comes from another project or package,
search your code for those calls.

**Fix.** Leave the output helper out. For `TestBedFactoryFixture`, see the next section. You can make these changes before
you upgrade: the new overloads exist from 10.2, and `GetScopedService<T>()` from 11.2.

| Before | After |
| ------ | ----- |
| `_fixture.GetServiceProvider(_testOutputHelper)` | `_fixture.GetServiceProvider()` |
| `_fixture.GetService<T>(_testOutputHelper)` | `_fixture.GetService<T>()` |
| `_fixture.GetKeyedService<T>("key", _testOutputHelper)` | `_fixture.GetKeyedService<T>("key")` |
| `_fixture.GetScopedService<T>(_testOutputHelper)` | `_fixture.GetScopedService<T>()` |
| `_fixture.GetAsyncScope(_testOutputHelper)` | `_fixture.GetAsyncScope()` |

This does not change where logs go: to the output of the test that is running. The helper received only what was logged
while no test was running. If you passed one of your own to capture that, add an `OutputLoggerProvider` for it in
[`AddLoggingProvider(...)`](#adding-custom-logging-provider). It then receives what the tests log as well.

The constructors of `TestBed<TFixture>` and `TestBedWithDI<TFixture>` that take an output helper are not deprecated.

**Opt-out.** This silences only these warnings, in the project file or in `Directory.Build.props`:

```xml
<PropertyGroup>
  <NoWarn>$(NoWarn);XUDI0001</NoWarn>
</PropertyGroup>
```

To see them without failing a build that treats warnings as errors, use `WarningsNotAsErrors` instead of `NoWarn`.

#### Replacing `TestBedFactoryFixture`

Derive the fixture from `TestBedFixture`, and let `ActivatorUtilities` of Microsoft.Extensions.DependencyInjection create
the objects:

```csharp
// Before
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
- `_fixture.GetServiceProvider()`, the root container, which `CreateTestInstance` uses.

Both ways of creating an object use the longest constructor that they have all parameters for, and the default value of an
optional parameter that is not registered. These are the differences. **Check classes with several constructors:** where the
table says that `CreateInstance` fails, it uses another public constructor without an error if one fits.

| Your code | `ActivatorUtilities.CreateInstance` | What to do |
| --------- | ----------------------------------- | ---------- |
| A parameter has `[FromKeyedService("key")]` | **Ignores the key.** It uses the service without a key if there is one, and fails otherwise | Use `[FromKeyedServices("key")]` of Microsoft.Extensions.DependencyInjection. `CreateTestInstance` knows it too, so change this first |
| A parameter has `[FromKeyedServices(key)]` with a key that is not a string | Uses the key. `CreateTestInstance` ignored it | Nothing, but the object can get another service than before |
| The constructor is not public | `A suitable constructor ... could not be located` | Make the constructor public. The class can stay internal |
| The constructor takes `ITestOutputHelper` or the fixture | `Unable to resolve service`, or the default value of an optional parameter | Pass them as arguments: `CreateInstance<Report>(scope.ServiceProvider, _testOutputHelper, _fixture)` |
| An argument is `null` or not used, or two parameters share one | Fails with one of these messages. Two arguments of the same type go to two parameters, where `CreateTestInstance` used the first one for both | Pass one argument for each parameter that needs one |
| Two constructors with the same number of parameters can be used | `Multiple constructors ... were found` | Put `[ActivatorUtilitiesConstructor]` on one of them |
| A constructor has `[ActivatorUtilitiesConstructor]` | Always uses that one. `CreateTestInstance` ignored the attribute | Remove the attribute if you want the longest one |
| The constructor throws, or a registered service cannot be created | You get that exception. `CreateTestInstance` tried another constructor or a default value, or hid the reason | Fix the error, or expect that exception in the test |

If you pass no arguments, you can also register the class in `AddServices` and get it like any other service, for example
with `[Inject]` or `_fixture.GetScopedService<Report>()`. If you want services in the constructor of a test class, there is
[constructor injection](#constructor-injection-into-test-classes-preview), which is still a preview.

## Running your tests on xUnit.net v4

Version 10.1.0 of this library builds against **xunit.v3 4.0.0**. Most of your test code carries over
unchanged, but the runner and the parallelization model both moved, so read this section before you upgrade.

### Microsoft Testing Platform is now required

xunit.v3 4.x runs on **Microsoft Testing Platform (MTP) v2**, and the .NET 10 SDK and later no longer bridge MTP
test projects through VSTest. Without any change, `dotnet test` fails during the build:

```text
error : Testing with VSTest target is no longer supported by Microsoft.Testing.Platform on .NET 10 SDK
and later. If you use dotnet test, you should opt-in to the new dotnet test experience.
```

Opt in once, per repository, by adding a `test` section to `global.json` next to your solution:

```json
{
  "test": {
    "runner": "Microsoft.Testing.Platform"
  }
}
```

That is the only change most projects need. Two follow-ups apply if you script `dotnet test` in CI, because
MTP rejects VSTest-only switches:

| VSTest (xUnit.net v3 3.x)                  | Microsoft Testing Platform (xUnit.net v4)                             |
| ------------------------------------------ | --------------------------------------------------------------------- |
| `--logger trx`                              | `--report-trx` (reference `Microsoft.Testing.Extensions.TrxReport`)     |
| `--collect "XPlat Code Coverage"` (coverlet) | `--coverage` (reference `Microsoft.Testing.Extensions.CodeCoverage`)    |
| `dotnet test MyTests.csproj`                | `dotnet test --project MyTests.csproj`                                  |

The examples project in this repository shows the resulting package set, and `azure-pipelines.yml` shows the
matching CI configuration.

### Full test parallelization

The headline v4 feature is the ability to run **every** test in an assembly concurrently, instead of only
parallelizing across test collections.

| `ParallelMode` | Behaviour                                                                       |
| -------------- | ------------------------------------------------------------------------------- |
| `None`         | Every test runs sequentially.                                                     |
| `Collections`  | Tests in different collections run concurrently; tests inside one do not. **Default.** |
| `All`          | Every test runs concurrently, regardless of collection or shared fixture.         |

The default is unchanged, so upgrading does not alter how your tests are scheduled. To opt in, either set it
in `testconfig.json` at the root of your test project:

```json
{
  "xUnit": {
    "parallelMode": "all"
  }
}
```

...or declare it in code:

```csharp
using Xunit.Sdk;
using Xunit.v3;

[assembly: Parallelization(Mode = ParallelMode.All)]
```

#### What this library guarantees under `ParallelMode.All`

`TestBedFixture` builds its container lazily on first use. As of 10.1.0 that initialization is **thread-safe**:
however many tests reach the fixture at once, exactly one `ServiceProvider` is built and every caller gets the
same instance. See `ParallelFixtureAccessTests` in the
[unit test project](https://github.com/Umplify/xunit-dependency-injection/tree/main/tests/Xunit.Microsoft.DependencyInjection.Tests) for the regression tests covering it.

#### What still needs your attention

A singleton is shared by every test that shares the fixture. Under `Collections` those tests run one at a time and
never observe each other. Under `All` they run simultaneously, and any singleton that carries mutable state —
counters, caches, collected output — will interleave across tests.

If you want per-test state, register the service as scoped. Because [each test has its own scope](#a-scope-for-each-test),
`[Inject]` and `GetService<T>()` then provide instances that no other test sees. If the fixture turns `UsePerTestScope`
off, tests share scoped services too.

You can also resolve a single service through a new scope, which hands out a fresh instance per call:

```csharp
var service = GetScopedService<IMyScopedService>();   // or _fixture.GetAsyncScope()
```

The instance stays usable until the calling test has finished and is then disposed. Tests running at the same
time never dispose each other's scoped services.

Otherwise, opt the affected scope out of parallelization. Once parallelization is disabled at one layer it
cannot be re-enabled below it:

```csharp
[CollectionDefinition("Dependency Injection", DisableParallelization = true)]  // whole collection
public class DependencyInjectionCollection { }

[TestClass(DisableParallelization = true)]                                     // one class
public class MyTests : TestBedWithDI<MyTestFixture> { }

[Fact(DisableParallelization = true)]                                          // one test
public void MyTest() { }
```

### Fixtures can hook the test lifecycle

v4 lets a fixture observe the assembly, collection, class, method and test lifecycle directly, which is a
natural fit for a `TestBedFixture` that needs per-class setup beyond its DI registrations:

```csharp
using Xunit.v3;

public class MyFixture : TestBedFixture, INotifyTestClassLifecycleAsync
{
    public ValueTask OnTestClassStartingAsync(IXunitTestClass testClass) => /* per-class setup */ default;

    public ValueTask OnTestClassFinishedAsync(IXunitTestClass testClass) => /* per-class teardown */ default;

    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton<IMyService, MyService>();
}
```

Synchronous counterparts (`INotifyTestClassLifecycle`) and equivalents for the other levels
(`INotifyTestAssemblyLifecycle`, `INotifyTestCollectionLifecycle`, `INotifyTestMethodLifecycle`,
`INotifyTestLifecycle`, `INotifyTestCaseLifecycle`, plus `...Async` variants) are available too. A working
example lives in `Fixtures/LifecycleAwareFixture.cs` and `LifecycleNotificationTests.cs`.

To observe individual tests, prefer `INotifyTestLifecycle`. `TestBedFixture` uses `INotifyTestLifecycleAsync` itself
to dispose the scopes behind `GetScopedService<T>()` and `UsePerTestScope`; a fixture that implements it again replaces
that. From 11.1 the scopes are then disposed as the last step of `TestBed<TFixture>.DisposeAsync()`: still after each
test, but before the fixture's own `OnTestFinishedAsync` runs. If that step does not run, because the test class does not
derive from `TestBed<TFixture>`, replaces `DisposeAsync` without calling it, or throws in its constructor or
`InitializeAsync`, they are disposed after the test case (from 12.0; before, with the fixture). `TestBedFixture` uses
`INotifyTestCaseLifecycleAsync` for that, so prefer `INotifyTestCaseLifecycle` as well. In a project that turns
[constructor injection](#constructor-injection-into-test-classes-preview) on, the scope behind injected constructor
parameters is always disposed before `OnTestFinishedAsync`.

From 11.2 the same goes for test methods: prefer `INotifyTestMethodLifecycle`, because `TestBedFixture` uses
`INotifyTestMethodLifecycleAsync` to dispose the services behind [`[ServiceData]`](#theory-data-from-services). If a
fixture implements that again, those services last until the fixture is disposed.

### Other v4 additions worth knowing

* **Test class and method orderers.** `ITestClassOrderer` and `ITestMethodOrderer` join the existing collection
  and case orderers. Ordering is applied collection → class → method → case.
* **Generic attributes.** `[TestCaseOrderer<TOrderer>]`, `[TestClassOrderer<TOrderer>]` and friends replace the
  `typeof(...)` form with a compile-time checked one.
* **Assertion improvements.** `Assert.All` / `Assert.AllAsync` take a `throwIfEmpty` argument so an empty
  collection can be treated as a failure, and `Assert.OverrideMaxStringLength`,
  `Assert.OverrideMaxEnumerableLength`, `Assert.OverrideMaxObjectDepth` and
  `Assert.OverrideMaxObjectMemberCount` let a single test widen the truncation limits in failure messages.
* **`removeAsyncSuffix`.** A `methodDisplayOptions` value that strips the `Async` suffix from test names.
* **Native AOT.** Test projects can now be published ahead-of-time compiled.
* **Retired platforms.** MTP v1 and Mono are no longer supported by xUnit.net.

Full details are in the [xUnit.net v3 4.0.0 release notes](https://xunit.net/releases/v3/4.0.0).

## Running tests in order

The library also has a bonus feature that simplifies running tests in order. The test class does not have to be derived from ```TestBed<T>``` class though and it can apply to all Xunit classes.

Decorate your Xunit test class with the following attribute and associate ```TestOrder(...)``` with ```Fact``` and ```Theory```:

```csharp
[TestMethodOrderer(typeof(TestPriorityOrderer))]
public class MyOrderedTests
{
    [Fact, TestOrder(1)]
    public void RunsFirst() { }

    [Fact, TestOrder(2)]
    public void RunsSecond() { }
}
```

On xUnit.net v4 you can use the generic form instead, which is checked at compile time:

```csharp
[TestMethodOrderer<TestPriorityOrderer>]
public class MyOrderedTests { }
```

> **Use `TestMethodOrderer`, not `TestCaseOrderer`, on xUnit.net v4.** v4 orders the methods of a class
> with an `ITestMethodOrderer` and only uses an `ITestCaseOrderer` to order the cases *within* one
> method (for example the rows of a `[Theory]`). A class decorated with
> `[TestCaseOrderer(typeof(TestPriorityOrderer))]` therefore runs its methods in the default order.
> `TestPriorityOrderer` implements both interfaces from 10.2. See `TestOrderingTests.cs` in the
> examples project.

> The string-based overload (`[TestCaseOrderer("Type.Full.Name", "AssemblyName")]`) was removed in
> xUnit.net v3 — replace it with `typeof(...)` or the generic attribute above.

Ordering only holds while the tests being ordered are not running concurrently. See
[Full test parallelization](#full-test-parallelization) below.

## Supporting configuration from `UserSecrets`

This library's `TestBedFixture` abstract class exposes an instance of `IConfigurationBuilder` that can be used to support `UserSecrets` when configuring the test projects:

```csharp
public IConfigurationBuilder ConfigurationBuilder { get; private set; }
```

## Examples

📖 **[Complete Examples Documentation](Examples.md)** - Comprehensive guide with working code examples

* **[Live Examples](https://github.com/Umplify/xunit-dependency-injection/tree/main/examples/Xunit.Microsoft.DependencyInjection.ExampleTests)** - View the complete working examples that demonstrate all features
* **Traditional approach**: See examples using `TestBed<TFixture>` and `_fixture.GetService<T>()`  
* **Constructor injection (preview)**: See `ConstructorInjectionTests.cs` for a test class that takes services as constructor parameters
* **Property injection**: See `PropertyInjectionTests.cs` for examples using `TestBedWithDI<TFixture>` with `[Inject]` attributes
* **Theory data from services**: See `ServiceDataTests.cs` for theories whose rows come from a method that takes services
* **Object creation**: See `CreateInstanceTests.cs` for objects that `ActivatorUtilities` creates with services of the fixture
* **Deprecated APIs**: See `DeprecatedApiTests.cs` for the APIs that are planned to be removed in 13.0
* **Keyed services**: See `KeyedServicesTests.cs` for keyed service examples
* **Configuration**: See `UserSecretTests.cs` for configuration and user secrets integration
* **Async disposal**: See `AsyncDisposableTests.cs` and `Fixtures/AsyncDisposableFixture.cs` for async teardown of `IAsyncDisposable` services
* **Advanced patterns**: See `AdvancedDependencyInjectionTests.cs` for `IOptions<T>`, `Func<T>`, and `Action<T>` examples
* **xUnit.net v4 lifecycle hooks**: See `Fixtures/LifecycleAwareFixture.cs` and `LifecycleNotificationTests.cs` for a fixture that reacts to test class start and finish
* **Parallel-safe fixtures**: See [`ParallelFixtureAccessTests.cs`](https://github.com/Umplify/xunit-dependency-injection/blob/main/tests/Xunit.Microsoft.DependencyInjection.Tests/ParallelFixtureAccessTests.cs) for the concurrency guarantees of `TestBedFixture`
* **Per-test scope**: See `PerTestScopeTests.cs` and `Fixtures/PerTestScopeFixture.cs` for scoped services that belong to one test
* **Scope validation**: See `ScopeValidationTests.cs` for what the container refuses, and how to turn that off
* **Generic host**: See `HostFixtureTests.cs` and `Fixtures/CatalogHostFixture.cs` for environment-specific settings and hosted services
* **ASP.NET Core application**: See [`WebApplicationFixtureTests.cs`](https://github.com/Umplify/xunit-dependency-injection/blob/main/examples/Xunit.Microsoft.DependencyInjection.AspNetCore.ExampleTests/WebApplicationFixtureTests.cs) for requests to an application whose services are replaced
* **Async initialization**: See `AsyncInitTests.cs` and `Fixtures/AsyncInitFixture.cs` for async fixture setup via `InitializeAsyncCore`
* **Logger options**: See `OutputLoggerOptionsTests.cs` for minimum level, scopes and UTC timestamps
* **Compile-time diagnostics**: See `InjectDiagnosticsTests.cs` for the forms of `[Inject]` that the analyzers accept, and [Compile-time diagnostics](DIAGNOSTICS.md) for every rule
* **Test output from services**: See `TestContextAccessorTests.cs` for a service that takes `ITestContextAccessor`

🏢 [Digital Silo](https://digitalsilo.io/)'s unit tests and integration tests are using this library in production.

### Troubleshooting Common Issues

#### Missing Dependencies
If you encounter build errors, ensure all required Microsoft.Extensions packages are installed with compatible versions.

#### Configuration File Issues
- Ensure `appsettings.json` is set to "Copy to Output Directory: Copy if newer" in file properties
- Configuration files must be valid JSON format

#### User Secrets Issues
- Initialize user secrets: `dotnet user-secrets init`
- Set secrets: `dotnet user-secrets set "SecretKey" "SecretValue"`

#### xUnit Version Compatibility
- For **xUnit** packages use Xunit.Microsoft.DependencyInjection versions **up to** 9.0.5
- For **xUnit.v3 3.x** packages use Xunit.Microsoft.DependencyInjection versions **9.1.0 - 10.0.5**
- For **xUnit.v3 4.x** packages use Xunit.Microsoft.DependencyInjection version **10.1.0 or later**

#### `dotnet test` fails with "Testing with VSTest target is no longer supported"
xUnit.net v4 runs on Microsoft Testing Platform, which the .NET 10 SDK and later will not launch through VSTest.
Add the `test` section to `global.json` as described in
[Running your tests on xUnit.net v4](#running-your-tests-on-xunitnet-v4).

#### Tests fail after upgrading to 12.0
Four defaults have changed. [Migrating to 12.0](#migrating-to-120) lists the symptoms, the fixes and the opt-outs.

#### Tests interfere with each other after enabling `ParallelMode.All`
Singletons are shared by every test using that fixture. For per-test state, register the service as scoped, so that
[the scope of each test](#a-scope-for-each-test) has its own instance. Otherwise disable
parallelization for the affected class with `[TestClass(DisableParallelization = true)]`. See
[Full test parallelization](#full-test-parallelization).

### Need Help?

- 📖 **[Complete Examples Documentation](Examples.md)** - Step-by-step examples for all features
- 🐛 **[GitHub Issues](https://github.com/Umplify/xunit-dependency-injection/issues)** - Report bugs or request features
- 📦 **[NuGet Package](https://www.nuget.org/packages/Xunit.Microsoft.DependencyInjection/)** - Latest releases and changelog
- 📋 **[Migration Guide](https://xunit.net/docs/getting-started/v3/migration)** - For xUnit.v3 migration
