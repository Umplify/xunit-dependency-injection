[![Build Status](https://dev.azure.com/umplify/Grain/_apis/build/status/Xunit/xunit-dependency-injection-PR?branchName=refs%2Fpull%2F94%2Fmerge)](https://dev.azure.com/umplify/Grain/_build/latest?definitionId=18&branchName=refs%2Fpull%2F94%2Fmerge)
![Nuget](https://img.shields.io/nuget/v/Xunit.Microsoft.DependencyInjection)
![Nuget](https://img.shields.io/nuget/dt/Xunit.Microsoft.DependencyInjection)

# Xunit Dependency Injection framework - .NET 10.0 and .NET 11.0

Xunit does not support any built-in dependency injection features, therefore developers have to come up with a solution to recruit their favourite dependency injection framework in their tests.

This library brings **Microsoft's dependency injection container** to Xunit by leveraging Xunit's fixture pattern and provides **four approaches** for dependency injection in your tests:

1. **🆕 Property Injection (Recommended)** - Clean, declarative syntax using `[Inject]` attributes on properties
2. **🧩 Constructor Injection (Preview)** - Take services as constructor parameters of the test class, from 11.1 ([how to turn it on](#constructor-injection-into-test-classes-preview))
3. **🔧 Traditional Fixture-Based** - Access services via `_fixture.GetService<T>(_testOutputHelper)` (fully backward compatible)
4. **⚡ Factory Pattern** - Create service objects with constructor injection from the fixture's container (experimental)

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
    [Inject(Required = true)] private IMyService MyService { get; set; } = null!;
    [Inject(Required = true)] private IMyScopedService MyScopedService { get; set; } = null!;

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
        var myService = _fixture.GetService<IMyService>(_testOutputHelper)!;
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
protected virtual bool UseStandardConfigurationPrecedence { get; }    // json < user secrets < env (from 10.2); default: false
protected virtual ServiceProviderOptions? GetServiceProviderOptions(); // container validation (from 10.2); default: null
protected virtual bool UsePerTestScope { get; }                       // a service scope for each test (preview, from 11.1); default: false, in TestBedHostFixture and TestBedWebApplicationFixture true
```

#### Validating the container

Override `GetServiceProviderOptions()` to turn on the container's own checks. With `ValidateScopes`,
resolving a scoped service from the root provider throws instead of silently creating a long-lived
instance; with `ValidateOnBuild`, missing dependencies are reported when the container is built.
Both are off by default.

```csharp
protected override ServiceProviderOptions? GetServiceProviderOptions()
    => new() { ValidateScopes = true, ValidateOnBuild = true };
```

With `ValidateScopes` on, resolve scoped services through a scope (`GetAsyncScope()`) rather than
`GetService<T>()`. See `ServiceProviderOptionsTests.cs` in the examples project. `[Inject]` cannot provide
scoped services either, unless the fixture also gives [each test its own scope](#a-scope-for-each-test-preview).
[Constructor injection](#constructor-injection-into-test-classes-preview) can.

#### A scope for each test (preview)

By default `[Inject]` properties come from the fixture's root container, so all tests that share the fixture
also share its scoped services. From 11.1 a fixture can give each test its own service scope instead:

```csharp
protected override bool UsePerTestScope => true;
```

| Resolved through | Default | With `UsePerTestScope` |
| ---------------- | ------- | ---------------------- |
| `[Inject]`, and `GetService<T>()`, `GetKeyedService<T>()` and `ResolveService()` of `TestBedWithDI` | root container | the test's scope |
| `GetScopedService<T>()` | a new scope per call | a new scope per call |
| Any other method called on the fixture, such as `_fixture.GetService<T>()` | unchanged | unchanged |

Everything injected into one test sees the same scoped instances, and the next test gets new ones. Each row of a
theory is a test of its own. The scope is disposed after the test class has been disposed, so the test class can
still use its services for cleanup. A service that fails to dispose fails the test. If a test times out, xUnit.net
abandons it while it is still running, and its scope is disposed at that point. If you construct a fixture yourself,
its scopes are released when you dispose it.

A test class that uses [constructor injection](#constructor-injection-into-test-classes-preview) gets the test's
scope whatever `UsePerTestScope` says.

This is a preview: it may change in any 11.x release. It is planned to become the default in 12.0. See
`PerTestScopeTests.cs` in the examples project.

Use `DisposeAsyncCore()` to clean up fixture-owned resources (for example, files, sockets, or external clients created by the fixture). Service cleanup for dependencies resolved from the DI container is handled by the framework during async teardown.

`TestBedFixture` now ignores any `TestAppSettings` entries whose `Filename` is null or empty before calling `AddJsonFile`. That means you can safely return placeholder descriptors or rely only on environment variables; optional JSON files can simply leave `Filename` blank and the framework skips them automatically when building the configuration root.
 
`GetConfigurationFiles(...)` method returns a collection of the configuration files in your Xunit test project to the framework. `AddServices(...)` method must be used to wire up the implemented services.

#### Secret manager

[Secret manager](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets?view=aspnetcore-8.0&tabs=windows#how-the-secret-manager-tool-works) is a great tool to store credentials, API keys, and other secret information for development purposes. This library has started supporting user secrets from version 8.2.0 onwards. To utilize user secrets in your tests, simply override the `virtual` method below from the `TestBedFixture` class:

```csharp
protected override void AddUserSecrets(IConfigurationBuilder configurationBuilder); 
```

##### Which source wins

By default the fixture adds user secrets *before* the JSON files from `GetTestAppSettings()`, so a key
in `appsettings.json` overrides the same key in user secrets; environment variables override both.
This is the reverse of the usual .NET order. From 10.2 a fixture can opt in to the standard order -
JSON files, then user secrets, then environment variables:

```csharp
protected override bool UseStandardConfigurationPrecedence => true;
```

The standard order is planned to become the default in 12.0. See `ConfigurationPrecedenceTests.cs`
in the examples project.

### Access the wired up services

There are two method that you can use to access the wired up service depending on your context:

```csharp
public T GetScopedService<T>(ITestOutputHelper testOutputHelper);
public T GetService<T>(ITestOutputHelper testOutputHelper);
```

`GetScopedService<T>` resolves from a new scope on every call. The scope is disposed when the test that made the
call has finished, after the test class's own cleanup, or with the fixture when no test was running. If you
construct a fixture yourself instead of letting xUnit.net create it, its scopes are released when you dispose it.
To release a service earlier, or to resolve several services from the same scope, use an async scope.

To access async scopes simply call the following method in the abstract fixture class:

```csharp
public AsyncServiceScope GetAsyncScope(ITestOutputHelper testOutputHelper);
```

From 10.2 the output helper is optional. These overloads take it from the running test, and loggers
created by the container always write to the output of the test that is running when they log:

```csharp
public ServiceProvider GetServiceProvider();
public T? GetService<T>();
public T? GetKeyedService<T>([DisallowNull] string key);
public AsyncServiceScope GetAsyncScope();
public T? GetScopedService<T>();   // from 11.2
```

### Accessing the keyed wired up services

You can call the following method to access the keyed already-wired up services:

```csharp
T? GetKeyedService<T>([DisallowNull] string key, ITestOutputHelper testOutputHelper);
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
  [A scope for each test](#a-scope-for-each-test-preview). `[Inject]` properties and `GetService<T>()` of the same test
  class use that scope too.
- **Existing test classes** keep working, with one difference: an optional constructor parameter whose service is
  registered now gets that service instead of its default, and the test then uses its own scope. Projects without
  the attribute do not change.

This is a preview: it may change in any 11.x release. It is tested with xunit.v3 4.0.0 and 4.0.4. It does not support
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

By default, `[Inject]` leaves a property `null` if the service cannot be resolved, and the test
then fails later with a `NullReferenceException`. Set `Required = true` to fail when the test class is
created instead, with a message that names the property, the service and the fixture:

```csharp
[Inject(Required = true)]
private ICalculator? Calculator { get; set; }

[Inject("Porsche", Required = true)]
private ICarMaker? Porsche { get; set; }
```

```
Cannot inject required property NeedsUnregisteredService.Service: IUnregisteredService is not registered in TestProjectFixture.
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

The `TestBedWithDI` class provides convenience methods that don't require the `_testOutputHelper` parameter:

```csharp
protected T? GetService<T>()
protected T? GetScopedService<T>()
protected T? GetKeyedService<T>(string key)
```

### Common mistakes

- **`[Inject]` on a field.** The attribute applies to properties only, so this does not compile.
- **A get-only property.** The property needs a setter (any accessibility, for example `private set`).
  A property without one is skipped, even with `Required = true` (`XUDI1001`).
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

### Factory Pattern (Experimental)

`TestBedFactoryFixture.CreateTestInstance<T>` creates service objects with constructor injection from the
fixture's container, plus any extra arguments you pass, much like `ActivatorUtilities.CreateInstance`. It
does not create test classes. For those, use [constructor injection](#constructor-injection-into-test-classes-preview).

See [CONSTRUCTOR_INJECTION.md](CONSTRUCTOR_INJECTION.md#factory-created-service-objects-experimental) for the factory-based approach.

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

**Scopes.** Unlike in other fixtures, [`UsePerTestScope`](#a-scope-for-each-test-preview) is `true` by default, so each
test has its own scope for `[Inject]` properties and the `GetService<T>()` of `TestBedWithDI`. Methods called on the
fixture itself, such as `_fixture.GetService<T>()`, use the root container, which refuses scoped services in
`Development`. Use `_fixture.GetScopedService<T>()` for those.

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

**Scopes.** [`UsePerTestScope`](#a-scope-for-each-test-preview) is `true` by default. The scope of the test is not the one
of a request: each request has its own, as always.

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

`[Inject]` properties and `GetService<T>()` resolve from the fixture's **root** container, so a registered
instance is shared by every test that shares the fixture. Under `Collections` those tests run one at a time and
never observe each other. Under `All` they run simultaneously, and any service that carries mutable state —
counters, caches, collected output — will interleave across tests.

If you want per-test state, register the service as scoped and let the fixture give
[each test its own scope](#a-scope-for-each-test-preview) (preview, from 11.1). `[Inject]` and `GetService<T>()`
then provide instances that no other test sees. [Constructor injection](#constructor-injection-into-test-classes-preview)
always does.

You can also resolve a single service through a new scope, which hands out a fresh instance per call:

```csharp
var service = GetScopedService<IMyScopedService>();   // or _fixture.GetAsyncScope(_testOutputHelper)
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
test, but before the fixture's own `OnTestFinishedAsync` runs. They last until the fixture is disposed only if that
step does not run, because the test class does not derive from `TestBed<TFixture>`, replaces `DisposeAsync` without
calling it, or throws in its constructor or `InitializeAsync`. In a project that turns
[constructor injection](#constructor-injection-into-test-classes-preview) on, they are disposed after the test case in
these cases too, and the scope behind injected constructor parameters always before `OnTestFinishedAsync`.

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
* **Traditional approach**: See examples using `TestBed<TFixture>` and `_fixture.GetService<T>(_testOutputHelper)`  
* **Constructor injection (preview)**: See `ConstructorInjectionTests.cs` for a test class that takes services as constructor parameters
* **Property injection**: See `PropertyInjectionTests.cs` for examples using `TestBedWithDI<TFixture>` with `[Inject]` attributes
* **Theory data from services**: See `ServiceDataTests.cs` for theories whose rows come from a method that takes services
* **Factory pattern**: See `FactoryConstructorInjectionTests.cs` for experimental creation of service objects with constructor injection
* **Keyed services**: See `KeyedServicesTests.cs` for keyed service examples
* **Configuration**: See `UserSecretTests.cs` for configuration and user secrets integration
* **Async disposal**: See `AsyncDisposableTests.cs` and `Fixtures/AsyncDisposableFixture.cs` for async teardown of `IAsyncDisposable` services
* **Advanced patterns**: See `AdvancedDependencyInjectionTests.cs` for `IOptions<T>`, `Func<T>`, and `Action<T>` examples
* **xUnit.net v4 lifecycle hooks**: See `Fixtures/LifecycleAwareFixture.cs` and `LifecycleNotificationTests.cs` for a fixture that reacts to test class start and finish
* **Parallel-safe fixtures**: See [`ParallelFixtureAccessTests.cs`](https://github.com/Umplify/xunit-dependency-injection/blob/main/tests/Xunit.Microsoft.DependencyInjection.Tests/ParallelFixtureAccessTests.cs) for the concurrency guarantees of `TestBedFixture`
* **Per-test scope (preview)**: See `PerTestScopeTests.cs` and `Fixtures/PerTestScopeFixture.cs` for scoped services that belong to one test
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

#### Tests interfere with each other after enabling `ParallelMode.All`
`[Inject]` resolves services from the fixture's root container, so stateful services are shared by every
test using that fixture. For per-test state, register them as scoped and set
[`UsePerTestScope`](#a-scope-for-each-test-preview), or resolve through `GetScopedService<T>()`. Otherwise disable
parallelization for the affected class with `[TestClass(DisableParallelization = true)]`. See
[Full test parallelization](#full-test-parallelization).

### Need Help?

- 📖 **[Complete Examples Documentation](Examples.md)** - Step-by-step examples for all features
- 🐛 **[GitHub Issues](https://github.com/Umplify/xunit-dependency-injection/issues)** - Report bugs or request features
- 📦 **[NuGet Package](https://www.nuget.org/packages/Xunit.Microsoft.DependencyInjection/)** - Latest releases and changelog
- 📋 **[Migration Guide](https://xunit.net/docs/getting-started/v3/migration)** - For xUnit.v3 migration
