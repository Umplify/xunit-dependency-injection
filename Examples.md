# Xunit Dependency Injection - Comprehensive Examples

This document provides comprehensive examples demonstrating all the ways to use the Xunit.Microsoft.DependencyInjection library. All examples are taken from working test code in the `examples/` directory.

## Table of Contents

1. [Basic Setup](#basic-setup)
2. [Constructor Injection (Preview)](#constructor-injection-preview)
3. [Traditional Fixture-Based Approach](#traditional-fixture-based-approach)
4. [Property Injection (Recommended)](#property-injection-recommended)
5. [Keyed Services](#keyed-services)
6. [Theory Data from Services](#theory-data-from-services)
7. [Factory Pattern (Experimental)](#factory-pattern-experimental)
8. [Configuration and User Secrets](#configuration-and-user-secrets)
9. [Advanced Dependency Injection Patterns](#advanced-dependency-injection-patterns)
10. [Service Lifetimes](#service-lifetimes)
11. [Test Ordering](#test-ordering)
12. [Asynchronous Fixture Initialization](#asynchronous-fixture-initialization)
13. [xUnit.net v4 Features](#xunitnet-v4-features)
14. [Logging to Test Output](#logging-to-test-output)
15. [Generic Host (11.2+)](#generic-host-112)
16. [ASP.NET Core Application (11.2+)](#aspnet-core-application-112)

## Basic Setup

### 1. Creating a Test Fixture

First, create a test fixture that derives from `TestBedFixture`:

```csharp
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Microsoft.DependencyInjection.Abstracts;

public class TestProjectFixture : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration? configuration)
        => services
        // Transient services - new instance for each injection
        .AddTransient<ICalculator, Calculator>()
        .AddTransient<ITransientService, TransientService>()
        .AddKeyedTransient<ICarMaker, Porsche>("Porsche")
        .AddKeyedTransient<ICarMaker, Toyota>("Toyota")

        // Scoped services - same instance within a scope (test)
        .AddScoped<IScopedService, ScopedService>()

        // Singleton services - same instance across entire application lifetime
        .AddSingleton<ISingletonService, SingletonService>()

        // Configure options
        .Configure<Options>(config => configuration?.GetSection("Options").Bind(config))
        .Configure<SecretValues>(config => configuration?.GetSection(nameof(SecretValues)).Bind(config));

    protected override IEnumerable<TestAppSettings> GetTestAppSettings()
    {
        yield return new() { Filename = "appsettings.json", IsOptional = false };
    }

    protected override void AddUserSecrets(IConfigurationBuilder configurationBuilder)
        => configurationBuilder.AddUserSecrets<TestProjectFixture>();
}
```

### 2. Configuration File

Create an `appsettings.json` file in your test project:

```json
{
  "Options": {
    "Rate": 10
  },
  "SecretValues": {
    "Secret1": "StoreSecret1InUserSecrets",
    "Secret2": "StoreSecret2InUserSecrets"
  }
}
```

### 3. Example Services

```csharp
public interface ICalculator
{
    Task<int> AddAsync(int x, int y);
}

public class Calculator : ICalculator
{
    private readonly Options _option;
    private readonly ILogger<Calculator> _logger;

    public Calculator(ILogger<Calculator> logger, IOptions<Options> option)
    {
        _option = option.Value;
        _logger = logger;
    }

    public Task<int> AddAsync(int x, int y)
    {
        var result = (x + y) * _option.Rate;
        _logger.LogInformation("The result is {@Result}", result);
        return Task.FromResult(result);
    }
}

public class Options
{
    public int Rate { get; set; }
}
```

## Constructor Injection (Preview)

**New in version 11.1+**: A test class can take services as constructor parameters. This is a preview and may change in
any 11.x release. [CONSTRUCTOR_INJECTION.md](CONSTRUCTOR_INJECTION.md#constructor-injection-into-test-classes-preview)
has the exact rules.

### Turning It On

One attribute turns it on for the whole test project (see `ConstructorInjectionSetup.cs`):

```csharp
using Xunit;
using Xunit.Microsoft.DependencyInjection.Attributes;

#pragma warning disable XUDI0002 // Constructor injection is a preview, so turning it on takes this one suppression.
[assembly: EnableConstructorInjection]
#pragma warning restore XUDI0002

// Optional: supplies every test class that has no fixture of its own.
[assembly: AssemblyFixture(typeof(TestProjectFixture))]
```

### From an Assembly Fixture

The test class needs no base class and no fixture (see `ConstructorInjectionTests.cs`):

```csharp
public class ConstructorInjectionTests(
    ICalculator calculator,
    IOptions<Options> options,
    [FromKeyedServices("Porsche")] ICarMaker porsche,
    ITestOutputHelper output)
{
    [Theory]
    [InlineData(5, 3)]
    [InlineData(10, 20)]
    public async Task CalculatorIsInjected(int x, int y)
    {
        var result = await calculator.AddAsync(x, y);

        output.WriteLine($"({x} + {y}) * {options.Value.Rate} = {result}");
        Assert.Equal(options.Value.Rate * (x + y), result);
    }

    [Fact]
    public void KeyedServiceIsInjected() => Assert.Equal("Porsche", porsche.Manufacturer);
}
```

### From a Class Fixture

A class fixture takes the place of the assembly fixture. Scoped services belong to one test, here to one row of the
theory (see `ConstructorInjectionClassFixtureTests.cs`, which also shows a class derived from `TestBedWithDI`):

```csharp
[TestClass(DisableParallelization = true)] // Only because the rows look at each other's service
public class ConstructorInjectionClassFixtureTests(ScopedLifetimeFixture fixture, DisposableScopedService service)
    : IClassFixture<ScopedLifetimeFixture>, IDisposable
{
    [Theory]
    [InlineData("one test")]
    [InlineData("another test")]
    public void EachTestHasItsOwnService(string test)
    {
        Assert.False(service.IsDisposed, $"The service of {test} is disposed.");

        // The service of the test before was disposed when that test finished.
        Assert.NotSame(fixture.ServiceOfEarlierTest, service);
        Assert.True(fixture.ServiceOfEarlierTest is null or { IsDisposed: true });
        fixture.ServiceOfEarlierTest = service;
    }

    // The scope outlives the test class instance, so cleanup can still use the service.
    public void Dispose() => service.Query();
}
```

### From a Collection Fixture

The classes of the collection share the singletons of its fixture (see `ConstructorInjectionCollectionFixtureTests.cs`):

```csharp
[CollectionDefinition(Name)]
public class ConstructorInjectionCollection : ICollectionFixture<TestProjectFixture>
{
    public const string Name = "Constructor injection";
}

[Collection(ConstructorInjectionCollection.Name)]
public class ConstructorInjectionCollectionFixtureTests(ISingletonService singleton, IScopedService scoped, TestProjectFixture fixture)
{
    [Fact]
    public void SingletonIsSharedByTheCollection()
        => Assert.Same(fixture.GetService<ISingletonService>(), singleton);

    [Fact]
    public void ScopedServiceIsNotShared()
        => Assert.NotSame(fixture.GetScopedService<IScopedService>(), scoped);
}
```

## Traditional Fixture-Based Approach

This is the classic approach that works with all versions of the library:

```csharp
using Microsoft.Extensions.Options;
using Xunit.Microsoft.DependencyInjection.Abstracts;

public class CalculatorTests : TestBed<TestProjectFixture>
{
    private readonly Options _options;

    public CalculatorTests(ITestOutputHelper testOutputHelper, TestProjectFixture fixture)
        : base(testOutputHelper, fixture) 
    {
        _options = _fixture.GetService<IOptions<Options>>(_testOutputHelper)!.Value;
    }

    [Theory]
    [InlineData(1, 2)]
    public async Task TestServiceAsync(int x, int y)
    {
        // Get service from fixture
        var calculator = _fixture.GetService<ICalculator>(_testOutputHelper)!;
        
        // Use the service
        var calculatedValue = await calculator.AddAsync(x, y);
        var expected = _options.Rate * (x + y);
        
        Assert.Equal(expected, calculatedValue);
    }

    [Theory]
    [InlineData(1, 2)]
    public async Task TestScopedServiceAsync(int x, int y)
    {
        // Get scoped service from fixture
        var calculator = _fixture.GetScopedService<ICalculator>(_testOutputHelper)!;
        
        var calculatedValue = await calculator.AddAsync(x, y);
        var expected = _options.Rate * (x + y);
        
        Assert.Equal(expected, calculatedValue);
    }
}
```

### Available Methods in Traditional Approach

- `_fixture.GetService<T>(_testOutputHelper)` - Gets a service instance
- `_fixture.GetScopedService<T>(_testOutputHelper)` - Gets a service from a new scope, disposed when the test finishes
- `_fixture.GetKeyedService<T>("key", _testOutputHelper)` - Gets a keyed service instance
- `_fixture.GetAsyncScope(_testOutputHelper)` - Gets an async service scope

From 10.2, each of these also has an overload without the output helper, for example `_fixture.GetService<T>()`.
For `GetScopedService` it was added in 11.2. The helper is taken from the running test. The examples are in
`MinimalConstructorTests.cs`.

## Property Injection (Recommended)

**New in version 9.2.0+**: Clean, declarative syntax using property injection with the `[Inject]` attribute:

```csharp
using Microsoft.Extensions.Options;
using Xunit.Microsoft.DependencyInjection.Abstracts;
using Xunit.Microsoft.DependencyInjection.Attributes;

/// <summary>
/// Example tests demonstrating property injection using the new TestBedWithDI base class
/// </summary>
public class PropertyInjectionTests : TestBedWithDI<TestProjectFixture>
{
    // Regular service injection
    [Inject]
    public ICalculator? Calculator { get; set; }

    [Inject]
    public IOptions<Options>? Options { get; set; }

    // Keyed service injection
    [Inject("Porsche")]
    internal ICarMaker? PorscheCarMaker { get; set; }

    [Inject("Toyota")]
    internal ICarMaker? ToyotaCarMaker { get; set; }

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

    [Fact]
    public void TestKeyedServicesThroughPropertyInjection()
    {
        // Arrange - keyed services are already injected via properties
        Assert.NotNull(PorscheCarMaker);
        Assert.NotNull(ToyotaCarMaker);

        // Assert
        Assert.Equal("Porsche", PorscheCarMaker.Manufacturer);
        Assert.Equal("Toyota", ToyotaCarMaker.Manufacturer);
    }

    [Theory]
    [InlineData(10, 20)]
    public async Task TestConvenienceMethodsStillWork(int x, int y)
    {
        // Demonstrate that convenience methods from the base class still work
        var calculator = GetService<ICalculator>();
        var options = GetService<IOptions<Options>>();
        var porsche = GetKeyedService<ICarMaker>("Porsche");

        Assert.NotNull(calculator);
        Assert.NotNull(options);
        Assert.NotNull(porsche);

        var result = await calculator.AddAsync(x, y);
        var expected = options.Value.Rate * (x + y);
        Assert.Equal(expected, result);
    }
}
```

### Common Mistakes

- **`[Inject]` on a field.** The attribute applies to properties only, so this does not compile.
- **A get-only property.** The property needs a setter (any accessibility, for example `private set`).
  A property without one is skipped, although it is required (`XUDI1001`).
- **Deriving from `TestBed<TFixture>`.** Only `TestBedWithDI<TFixture>` processes `[Inject]`. With
  `TestBed<TFixture>` the attribute is ignored and the property is never set (`XUDI1002`).

From 11.1 the package's analyzers report the last two while you type. See [Compile-time diagnostics](DIAGNOSTICS.md).

### Benefits of Property Injection

- ✅ **Clean, declarative syntax** - Use `[Inject]` attribute on properties
- ✅ **No manual fixture calls** - Dependencies available immediately in test methods  
- ✅ **Full keyed services support** - Both regular and keyed services work seamlessly
- ✅ **Backward compatible** - All existing `TestBed<TFixture>` code continues to work unchanged
- ✅ **Gradual migration** - Adopt new approach incrementally without breaking existing tests

### Available Methods in Property Injection Approach

- `GetService<T>()` - Gets a service instance (no `_testOutputHelper` parameter needed)
- `GetScopedService<T>()` - Gets a service from a new scope, disposed when the test finishes
- `GetKeyedService<T>("key")` - Gets a keyed service instance

### Single-Argument Constructor (10.2+)

The test class can accept only the fixture. The output helper is taken from `TestContext.Current`
(see `MinimalConstructorTests.cs`):

```csharp
public class MinimalConstructorTests(TestProjectFixture fixture) : TestBedWithDI<TestProjectFixture>(fixture)
{
    [Inject]
    private ICalculator? Calculator { get; set; }

    [Fact]
    public void PropertiesAreInjected() => Assert.NotNull(Calculator);

    [Fact]
    public void OutputHelperComesFromTheCurrentTest()
        => Assert.Same(TestContext.Current.TestOutputHelper, _testOutputHelper);
}
```

### Required Injection (10.2+)

From 12.0, `[Inject]` makes test-class construction fail with a clear message if the service cannot be resolved.
`Required = false` leaves the property `null` instead, as `[Inject]` did in 11.x (see `RequiredInjectionTests.cs`):

```csharp
public class RequiredInjectionTests(TestProjectFixture fixture) : TestBedWithDI<TestProjectFixture>(fixture)
{
    [Inject]
    private ICalculator Calculator { get; set; } = null!;

    [Inject("Porsche")]
    private ICarMaker Porsche { get; set; } = null!;

    [Fact]
    public void MissingServiceThrowsWithAClearMessage()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => new NeedsUnregisteredService(_fixture));

        Assert.Contains(nameof(IUnregisteredService), exception.Message);
        Assert.Contains(nameof(TestProjectFixture), exception.Message);
    }

    [Fact]
    public void OptOut_MissingServiceIsLeftNull()
        => Assert.Null(new OptionalUnregisteredService(_fixture).Service);

    public class NeedsUnregisteredService(TestProjectFixture fixture) : TestBedWithDI<TestProjectFixture>(fixture)
    {
        [Inject]
        public IUnregisteredService Service { get; set; } = null!;
    }

    public class OptionalUnregisteredService(TestProjectFixture fixture) : TestBedWithDI<TestProjectFixture>(fixture)
    {
        [Inject(Required = false)]
        public IUnregisteredService? Service { get; set; }
    }
}
```

## Keyed Services

Keyed services let you register multiple implementations of the same interface under different keys. They were introduced in .NET 8 and are fully supported by this library:

### Traditional Approach with Keyed Services

```csharp
public class KeyedServicesTests : TestBed<TestProjectFixture>
{
    public KeyedServicesTests(ITestOutputHelper testOutputHelper, TestProjectFixture fixture) 
        : base(testOutputHelper, fixture)
    {
    }

    [Theory]
    [InlineData("Porsche")]
    [InlineData("Toyota")]
    public void GetKeyedService(string key)
    {
        var carMaker = _fixture.GetKeyedService<ICarMaker>(key, _testOutputHelper)!;
        Assert.Equal(key, carMaker.Manufacturer);
    }
}
```

### Property Injection with Keyed Services

```csharp
public class PropertyInjectionTests : TestBedWithDI<TestProjectFixture>
{
    [Inject("Porsche")]
    internal ICarMaker? PorscheCarMaker { get; set; }

    [Inject("Toyota")]
    internal ICarMaker? ToyotaCarMaker { get; set; }

    // ... constructor and other code ...

    [Fact]
    public void TestKeyedServices()
    {
        Assert.NotNull(PorscheCarMaker);
        Assert.NotNull(ToyotaCarMaker);
        Assert.Equal("Porsche", PorscheCarMaker.Manufacturer);
        Assert.Equal("Toyota", ToyotaCarMaker.Manufacturer);
    }
}
```

### Keyed Service Registration

```csharp
protected override void AddServices(IServiceCollection services, IConfiguration? configuration)
    => services
    .AddKeyedTransient<ICarMaker, Porsche>("Porsche")
    .AddKeyedTransient<ICarMaker, Toyota>("Toyota");

public interface ICarMaker
{
    string Manufacturer { get; }
}

public class Porsche : ICarMaker
{
    public string Manufacturer => "Porsche";
}

public class Toyota : ICarMaker
{
    public string Manufacturer => "Toyota";
}
```

## Theory Data from Services

From 11.2, the rows of a theory can come from a method that takes services as parameters (see `ServiceDataTests.cs`):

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

    // Constant arguments come first, then the services. Keyed services work as in a constructor.
    public static async IAsyncEnumerable<(string, ICarMaker)> CarMakers(
        string suffix, [FromKeyedServices("Porsche")] ICarMaker porsche, [FromKeyedServices("Toyota")] ICarMaker toyota)
    {
        yield return ("Porsche" + suffix, porsche);
        await Task.Yield();
        yield return ("Toyota" + suffix, toyota);
    }

    [Theory]
    [ServiceData(nameof(CarMakers), "!")]
    public void RowsCanContainServices(string expected, ICarMaker carMaker)
        => Assert.Equal(expected, carMaker.Manufacturer + "!");
}
```

The rows are read when the theory runs, because there is no fixture before that. Test Explorer and `--list-tests` show
the whole theory as one test until then. The results list every row. The README has
[the details](README.md#theory-data-from-services).

## Factory Pattern (Experimental)

`TestBedFactoryFixture.CreateTestInstance<T>` creates service objects with constructor injection from the
fixture's container, plus any extra arguments you pass, much like `ActivatorUtilities.CreateInstance`. It
does not create test classes. For those, use [constructor injection](#constructor-injection-preview).

### Factory Fixture Setup

```csharp
public class FactoryTestProjectFixture : TestBedFactoryFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration? configuration)
        => services
        .AddTransient<ICalculator, Calculator>()
        .AddKeyedTransient<ICarMaker, Porsche>("Porsche")
        .AddKeyedTransient<ICarMaker, Toyota>("Toyota")
        .Configure<Options>(config => configuration?.GetSection("Options").Bind(config));

    // GetTestAppSettings and AddUserSecrets are the same as in TestProjectFixture
}
```

### Factory Tests

```csharp
/// <summary>
/// Example tests demonstrating factory-based constructor injection into service objects,
/// which the fixture creates from its container. The test class itself is not created this way.
/// </summary>
public class FactoryConstructorInjectionTests : TestBed<FactoryTestProjectFixture>
{
    public FactoryConstructorInjectionTests(ITestOutputHelper testOutputHelper, FactoryTestProjectFixture fixture)
        : base(testOutputHelper, fixture)
    {
    }

    [Fact]
    public async Task TestSimpleConstructorInjectionViaFactory()
    {
        // Arrange - Create instance with constructor injection via factory
        var simpleService = _fixture.CreateTestInstance<SimpleService>(_testOutputHelper);

        // Act
        var result = await simpleService.CalculateAsync(10, 5);
        var rate = simpleService.GetRate();

        // Assert
        var expected = rate * (10 + 5);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void TestFactoryWithAdditionalParameters()
    {
        // Create a custom test class that needs both DI services and custom parameters
        var testString = "test-data";
        var testInstance = _fixture.CreateTestInstance<CustomTestClass>(_testOutputHelper, testString);

        Assert.NotNull(testInstance.Calculator);
        Assert.Equal(testString, testInstance.CustomData);
    }
}

/// <summary>
/// Example class that demonstrates constructor injection with both DI services
/// and custom parameters
/// </summary>
public class CustomTestClass
{
    public ICalculator Calculator { get; }
    public string CustomData { get; }

    public CustomTestClass(ICalculator calculator, string customData)
    {
        Calculator = calculator ?? throw new ArgumentNullException(nameof(calculator));
        CustomData = customData ?? throw new ArgumentNullException(nameof(customData));
    }
}
```

## Configuration and User Secrets

### Configuration Setup

The library supports configuration files and user secrets for sensitive data:

```csharp
protected override IEnumerable<TestAppSettings> GetTestAppSettings()
{
    yield return new() { Filename = "appsettings.json", IsOptional = false };
}

protected override void AddUserSecrets(IConfigurationBuilder configurationBuilder)
    => configurationBuilder.AddUserSecrets<TestProjectFixture>();
```

### Configuration Precedence (10.2+)

From 12.0, fixtures use the standard .NET order by default: JSON files, then user secrets, then environment variables.
Before, `appsettings.json` won over user secrets. A fixture can go back to that.
`ConfigurationPrecedenceTests.cs` shows both orders, using an in-memory source in place of user secrets:

```csharp
public class LegacyConfigurationPrecedenceFixture : ConfigurationPrecedenceFixture
{
    protected override bool UseStandardConfigurationPrecedence => false;
}
```

### Validating the Container (10.2+)

From 12.0 the container validates scopes by default: the root container and singletons cannot use a scoped service. The
message says what to do instead (see `ScopeValidationTests.cs`):

```csharp
public class ScopeValidationTests(ScopeValidationFixture fixture, NoScopeValidationFixture noValidationFixture)
    : TestBedWithDI<ScopeValidationFixture>(fixture), IClassFixture<NoScopeValidationFixture>
{
    [Fact]
    public void ByDefault_TheRootContainerRefusesScopedServices()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => _fixture.GetService<IScopedService>());

        Assert.Contains(nameof(IScopedService), exception.Message);
        Assert.Contains("GetScopedService", exception.Message);
    }
}
```

Override `GetServiceProviderOptions()` to turn this off:

```csharp
public class NoScopeValidationFixture : ScopeValidationFixture
{
    protected override ServiceProviderOptions? GetServiceProviderOptions() => new() { ValidateScopes = false };
}
```

Or to validate all registrations when the container is built as well (see `ServiceProviderOptionsTests.cs`):

```csharp
public class ValidatingFixture : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddScoped<IScopedService, ScopedService>();

    protected override ServiceProviderOptions? GetServiceProviderOptions()
        => new() { ValidateScopes = true, ValidateOnBuild = true };
}
```

### Using Configuration in Tests

```csharp
public class UserSecretTests : TestBed<TestProjectFixture>
{
    public UserSecretTests(ITestOutputHelper testOutputHelper, TestProjectFixture fixture) 
        : base(testOutputHelper, fixture)
    {
    }

    [Fact]
    public void TestSecretValues()
    {
        /*
         * Create a user secret entry like the following payload in user secrets:
         * 
         * "SecretValues": {
         *   "Secret1": "secret1value",
         *   "Secret2": "secret2value"
         * }
         */
        var secretValues = _fixture.GetService<IOptions<SecretValues>>(_testOutputHelper)!.Value;
        Assert.NotEmpty(secretValues?.Secret1 ?? string.Empty);
        Assert.NotEmpty(secretValues?.Secret2 ?? string.Empty);
    }
}

public record SecretValues
{
    public string? Secret1 { get; set; }
    public string? Secret2 { get; set; }
}
```

### Setting Up User Secrets

1. Right-click your test project and select "Manage User Secrets"
2. Add your secret configuration:

```json
{
  "SecretValues": {
    "Secret1": "secret1value",
    "Secret2": "secret2value"
  }
}
```

## Advanced Dependency Injection Patterns

### IOptions<T> Pattern

```csharp
public class AdvancedDependencyInjectionTests : TestBedWithDI<TestProjectFixture>
{
    [Inject]
    public IOptions<Options>? Options { get; set; }

    [Fact]
    public void TestOptionsPattern()
    {
        Assert.NotNull(Options);
        Assert.True(Options.Value.Rate > 0);
    }
}
```

### Func<T> Factory Pattern

Register and use service factories:

```csharp
// In fixture
protected override void AddServices(IServiceCollection services, IConfiguration? configuration)
    => services
    .AddTransient<ICalculator, Calculator>()
    .AddTransient<Func<ICalculator>>(provider => () => provider.GetService<ICalculator>()!);

// In tests
[Inject]
public Func<ICalculator>? CalculatorFactory { get; set; }

[Fact]
public async Task TestFactoryPattern()
{
    Assert.NotNull(CalculatorFactory);
    
    var calculator = CalculatorFactory();
    var result = await calculator.AddAsync(1, 2);
    
    Assert.True(result > 0);
}
```

### Action<T> Pattern

```csharp
[Fact]
public void TestActionTPatternWithServices()
{
    var calculatorResults = new List<int>();
    
    Action<ICalculator> calculatorAction = async calc =>
    {
        var result = await calc.AddAsync(10, 5);
        calculatorResults.Add(result);
    };

    // Use the action with injected calculator
    calculatorAction(Calculator!);
    
    Assert.Single(calculatorResults);
    Assert.True(calculatorResults[0] > 0);
}
```

## Service Lifetimes

### Transient Services

New instance for each injection:

```csharp
public class TransientServiceTests : TestBed<TestProjectFixture>
{
    [Fact]
    public void TestTransientServicesAreDifferentInstances()
    {
        var service1 = _fixture.GetService<ITransientService>(_testOutputHelper)!;
        var service2 = _fixture.GetService<ITransientService>(_testOutputHelper)!;

        Assert.NotEqual(service1.InstanceId, service2.InstanceId);
    }
}
```

### Scoped Services

Same instance within a scope. Every `GetScopedService<T>()` call creates its own scope, which stays alive until
the test has finished, including the test class's own cleanup (see `ScopedServiceLifetimeTests.cs`):

```csharp
public class ScopedServiceLifetimeTests(ITestOutputHelper testOutputHelper, ScopedLifetimeFixture fixture)
    : TestBedWithDI<ScopedLifetimeFixture>(testOutputHelper, fixture)
{
    [Fact]
    public void EachCallReturnsAServiceFromItsOwnScope()
        => Assert.NotSame(
            GetScopedService<DisposableScopedService>(),
            _fixture.GetScopedService<DisposableScopedService>(_testOutputHelper));
}
```

To resolve several services from one scope, create it with `_fixture.GetAsyncScope()` and dispose it yourself.

### A Scope for Each Test

From 12.0 each test has its own scope by default. `[Inject]` properties and `GetService<T>()` of `TestBedWithDI`
provide scoped services that belong to one test and are disposed after it (see `PerTestScopeTests.cs`):

```csharp
public class PerTestScopeFixture : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddScoped<DisposableScopedService>();
}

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

Methods called on the fixture itself, such as `_fixture.GetService<T>()`, use the root container, which refuses scoped
services. To let all tests share the scoped services instead, as in 11.x, turn the scopes off:

```csharp
public class SharedScopeFixture : PerTestScopeFixture
{
    protected override bool UsePerTestScope => false;
}
```

### Singleton Services

Same instance across entire application lifetime:

```csharp
public class SingletonServiceTests : TestBed<TestProjectFixture>
{
    [Fact]
    public void TestSingletonServicesAreSameInstance()
    {
        var service1 = _fixture.GetService<ISingletonService>(_testOutputHelper)!;
        var service2 = _fixture.GetService<ISingletonService>(_testOutputHelper)!;

        Assert.Equal(service1.InstanceId, service2.InstanceId);
    }
}
```

## Test Ordering

The library provides a bonus feature for running tests in order:

```csharp
[TestMethodOrderer(typeof(TestPriorityOrderer))]   // or [TestMethodOrderer<TestPriorityOrderer>]
public class TestOrderingTests
{
    private static readonly List<string> s_executed = [];

    [Fact, TestOrder(3)]
    public void A_RunsThird()
    {
        s_executed.Add(nameof(A_RunsThird));
        Assert.Equal([nameof(C_RunsFirst), nameof(B_RunsSecond), nameof(A_RunsThird)], s_executed);
    }

    [Fact, TestOrder(2)]
    public void B_RunsSecond() => s_executed.Add(nameof(B_RunsSecond));

    [Fact, TestOrder(1)]
    public void C_RunsFirst() => s_executed.Add(nameof(C_RunsFirst));
}
```

On xUnit.net v4 the orderer must be applied with `[TestMethodOrderer]`. v4 uses `[TestCaseOrderer]`
only to order the cases within a single method, so `[TestCaseOrderer(typeof(TestPriorityOrderer))]` on a
class no longer changes the order of its methods. `TestOrderingTests.cs` checks the order of execution.

## Asynchronous Fixture Initialization

`TestBedFixture` implements xUnit.net's `IAsyncLifetime`. Override `InitializeAsyncCore()` for setup that
must be awaited before any test uses the fixture - starting a Testcontainer, seeding a database, fetching
remote configuration. xUnit.net awaits it once after construction, and because the container is built lazily
on first use, values produced here can feed the registrations in `AddServices`:

```csharp
public class AsyncInitFixture : TestBedFixture
{
    private string? _connectionString;

    protected override async ValueTask InitializeAsyncCore()
    {
        // Stands in for genuinely asynchronous work: starting a Testcontainer,
        // seeding a database, fetching configuration from a remote source, etc.
        await Task.Yield();
        _connectionString = "Server=initialized-async";
    }

    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton(new AsyncInitOptions(_connectionString!));
}
```

```csharp
public class AsyncInitTests(ITestOutputHelper testOutputHelper, AsyncInitFixture fixture)
    : TestBed<AsyncInitFixture>(testOutputHelper, fixture)
{
    [Fact]
    public void ValueProducedDuringInitializationIsRegisteredInTheContainer()
    {
        var options = _fixture.GetService<AsyncInitOptions>(_testOutputHelper);

        Assert.NotNull(options);
        Assert.Equal("Server=initialized-async", options.ConnectionString);
    }
}
```

The container does not exist while `InitializeAsyncCore` runs, so it cannot resolve services - it prepares
the inputs that `AddServices` registers. Pair it with `DisposeAsyncCore()` for teardown; both are `virtual`
no-ops by default. The full example lives in `Fixtures/AsyncInitFixture.cs` and `AsyncInitTests.cs`.

## xUnit.net v4 Features

These examples target `xunit.v3` 4.0.0 and Xunit.Microsoft.DependencyInjection 10.2.0 or later. Remember that
v4 runs on Microsoft Testing Platform, so your repository needs a `global.json` containing:

```json
{
  "test": {
    "runner": "Microsoft.Testing.Platform"
  }
}
```

### Fixture lifecycle notifications

A fixture can react to the test class that consumes it, without introducing a second fixture type:

```csharp
using Xunit.v3;

public class LifecycleAwareFixture : TestBedFixture, INotifyTestClassLifecycleAsync
{
    private readonly List<string> _startedClasses = [];

    public IReadOnlyList<string> StartedClasses => _startedClasses;

    public ValueTask OnTestClassStartingAsync(IXunitTestClass testClass)
    {
        _startedClasses.Add(testClass.TestClassSimpleName);
        return default;
    }

    public ValueTask OnTestClassFinishedAsync(IXunitTestClass testClass) => default;

    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton<ICalculator, Calculator>();
}
```

```csharp
public class LifecycleNotificationTests : TestBedWithDI<LifecycleAwareFixture>
{
    private readonly LifecycleAwareFixture _lifecycleFixture;

    public LifecycleNotificationTests(ITestOutputHelper testOutputHelper, LifecycleAwareFixture fixture)
        : base(testOutputHelper, fixture) => _lifecycleFixture = fixture;

    [Fact]
    public void FixtureIsNotifiedThatTheTestClassStarted()
        => Assert.Contains(nameof(LifecycleNotificationTests), _lifecycleFixture.StartedClasses);
}
```

Equivalents exist for the assembly, collection, method, test and test case levels, in both synchronous
(`INotifyTestClassLifecycle`) and asynchronous forms.

### Running every test in parallel

`ParallelMode.All` runs all tests concurrently, including tests that share a fixture. Enable it in
`testconfig.json` at the root of your test project:

```json
{
  "xUnit": {
    "parallelMode": "all"
  }
}
```

`TestBedFixture` builds its container under a lock, so concurrent first access still produces a single
`ServiceProvider`:

```csharp
[Fact]
public void GetServiceProvider_ConcurrentFirstAccess_BuildsSingleProvider()
{
    using var fixture = new TestProjectFixture();
    var outputHelper = TestContext.Current.TestOutputHelper!;

    var providers = new ServiceProvider[64];
    Parallel.For(0, providers.Length, i => providers[i] = fixture.GetServiceProvider(outputHelper));

    Assert.Single(providers.Distinct());
}
```

What the library cannot make safe for you is shared *state*. A stateful singleton is shared by every test using
that fixture and those tests now run at the same time. Register such a service as scoped, so that
[the scope of each test](#a-scope-for-each-test) has its own instance, or resolve per-test state through a new scope:

```csharp
var scoped = GetScopedService<IScopedService>();   // fresh instance per call, disposed when the test finishes
```

...or opt the class out of parallelization:

```csharp
[TestClass(DisableParallelization = true)]
public class ScopedServiceTests : TestBedWithDI<TestProjectFixture> { }
```

`DisableParallelization` is also available on `[CollectionDefinition]`, `[Fact]`, `[Theory]` and theory data
rows. Once disabled at one layer it cannot be re-enabled below it.

### Ordering test classes and methods

Alongside the existing collection and case orderers, v4 adds `ITestClassOrderer` and `ITestMethodOrderer`,
applied via `[TestClassOrderer<TOrderer>]` and `[TestMethodOrderer<TOrderer>]`. Ordering runs
collection → class → method → case.

## Logging to Test Output

### Logger Options (11.1+)

Override `ConfigureOutputLogger` to filter and format what the built-in logger writes
(see `OutputLoggerOptionsTests.cs`):

```csharp
public class OutputLoggerOptionsFixture : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration) { }

    protected override void ConfigureOutputLogger(OutputLoggerOptions options)
    {
        options.MinimumLevel = LogLevel.Warning;
        options.IncludeScopes = true;
        options.IncludeCategory = false;
        options.UseUtcTimestamp = true;
        options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffK";
    }
}
```

```csharp
var logger = _fixture.GetService<ILogger<OutputLoggerOptionsTests>>(_testOutputHelper)!;

using (logger.BeginScope("order {OrderId}", 42))
using (logger.BeginScope("payment"))
{
    logger.LogWarning("declined"); // Warning => order 42 => payment : declined :: <UTC time>
}
```

`MinimumLevel` cannot show more than the container's logging filters let through; see the
[logger options in the README](README.md#logger-options).

### Writing from a Service (11.1+)

`ITestContextAccessor` is registered by the fixture, so a service can write to the output of the test
that is calling it (see `TestContextAccessorTests.cs`):

```csharp
public class OutputWritingGateway(ITestContextAccessor testContextAccessor)
{
    public void Charge(string orderId)
        => testContextAccessor.Current.TestOutputHelper?.WriteLine($"charging {orderId}");
}
```

## Generic Host (11.2+)

`TestBedHostFixture` runs the application's services in a generic host. The example application registers its services
on the host builder, as its `Program.cs` does:

```csharp
public static IHostApplicationBuilder AddCatalog(this IHostApplicationBuilder builder)
{
    builder.Services
        .Configure<CatalogOptions>(builder.Configuration.GetSection("Catalog"))
        .AddSingleton<Catalog>()
        .AddHostedService<CatalogLoader>();
    return builder;
}
```

The fixture makes the same call. `AddServices` runs afterwards, so it can replace services of the application:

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

Hosted services have started before the first test, and `appsettings.Development.json` overrides `appsettings.json`:

```csharp
public class HostFixtureTests(CatalogHostFixture fixture) : TestBedWithDI<CatalogHostFixture>(fixture)
{
    [Inject]
    private Catalog Catalog { get; set; } = null!;

    [Inject]
    private IOptions<CatalogOptions> Options { get; set; } = null!;

    [Fact]
    public void HostedServiceHasStarted() => Assert.True(Catalog.IsLoaded);

    [Fact]
    public void SettingsOfTheEnvironmentOverrideTheOthers()
    {
        Assert.True(_fixture.GetService<IHostEnvironment>()!.IsDevelopment());
        Assert.Equal("sample data", Options.Value.Source);  // appsettings.Development.json
        Assert.Equal(50, Options.Value.PageSize);           // appsettings.json
    }
}
```

To run the application in another environment, override `EnvironmentName`:

```csharp
public class ProductionCatalogHostFixture : CatalogHostFixture
{
    protected override string EnvironmentName => Environments.Production;
}
```

`HostFixtureTests.cs` also shows that hosted services stop with the fixture. The
[README](README.md#testing-an-application-built-on-the-generic-host) has the order of configuration sources and the
differences from the application.

## ASP.NET Core Application (11.2+)

`TestBedWebApplicationFixture<TProgram>` is in the package `Xunit.Microsoft.DependencyInjection.AspNetCore`. The example
application is a minimal API:

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<IExchangeRates, CentralBankExchangeRates>();
builder.Services.AddScoped<PriceCalculator>();

var app = builder.Build();
app.MapGet("/prices/{currency}", (string currency, decimal amount, PriceCalculator calculator) => calculator.Convert(amount, currency));
app.Run();
```

The fixture runs it in memory and replaces the service that tests must not depend on:

```csharp
public class ExampleWebAppFixture : TestBedWebApplicationFixture<Program>
{
    // Runs after the registrations in Program.cs, so what is registered here replaces them.
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton<IExchangeRates, FakeExchangeRates>();
}
```

Injected services are the ones that the endpoints use, and the logs of a request are in the output of its test:

```csharp
public class WebApplicationFixtureTests(ExampleWebAppFixture fixture) : TestBedWithDI<ExampleWebAppFixture>(fixture)
{
    [Inject]
    private IExchangeRates Rates { get; set; } = null!;

    [Fact]
    public async Task EndpointUsesTheFake()
    {
        ((FakeExchangeRates)Rates).Rate = 3;

        // 10 * 3, and the fee in appsettings.Development.json of the application.
        Assert.Equal(31, await GetPriceAsync("/prices/EUR?amount=10"));
    }

    [Fact]
    public async Task LogsOfARequestAreInTheOutputOfTheTest()
    {
        await GetPriceAsync("/prices/CHF?amount=20");

        Assert.Contains("Converting 20 to CHF with a fee of 1", _testOutputHelper.Output);
    }

    private Task<decimal> GetPriceAsync(string path)
        => _fixture.CreateClient().GetFromJsonAsync<decimal>(path, TestContext.Current.CancellationToken);
}
```

The [README](README.md#testing-an-aspnet-core-application) describes the configuration, how to refer to `Program`, and
the limits.

## Best Practices

1. **Use Property Injection for new projects** - It provides the cleanest syntax
2. **Gradual Migration** - You can mix both approaches in the same test suite
3. **Keyed Services** - Use for multiple implementations of the same interface
4. **Configuration** - Store non-sensitive data in `appsettings.json`, sensitive data in user secrets
5. **Service Lifetimes** - Choose appropriate lifetimes based on your testing needs
6. **Factory Pattern** - Use to create service objects with constructor injection when needed
7. **Test Ordering** - Use sparingly, only when tests have dependencies on each other

## Migration Guide

### From Traditional to Property Injection

**Before:**
```csharp
public class MyTests : TestBed<TestProjectFixture>
{
    [Fact]
    public async Task TestCalculation()
    {
        var calculator = _fixture.GetService<ICalculator>(_testOutputHelper);
        var result = await calculator.AddAsync(1, 2);
        Assert.Equal(30, result); // (1 + 2) * the Rate of 10 in appsettings.json
    }
}
```

**After:**
```csharp
public class MyTests : TestBedWithDI<TestProjectFixture>
{
    [Inject] private ICalculator Calculator { get; set; } = null!;
    
    [Fact]
    public async Task TestCalculation()
    {
        var result = await Calculator.AddAsync(1, 2);
        Assert.Equal(30, result); // (1 + 2) * the Rate of 10 in appsettings.json
    }
}
```

This concludes the comprehensive examples for the Xunit.Microsoft.DependencyInjection library. For more details, visit the [repository examples](https://github.com/Umplify/xunit-dependency-injection/tree/main/examples/Xunit.Microsoft.DependencyInjection.ExampleTests).