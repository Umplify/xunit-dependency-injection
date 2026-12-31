<a id="constructor-dependency-injection"></a>

# Constructor injection, property injection and factory-created services

This document describes constructor and property injection into test classes, and the factory fixture that creates service objects. All are fully backward compatible with the existing fixture-based approach.

## Overview

The framework supports three approaches for dependency injection into test classes:

1. **Constructor Injection** (preview, 11.1+) - Take services as constructor parameters of the test class
2. **Property Injection** - Set `[Inject]` properties on the test class while it is being constructed
3. **Traditional Fixture-Based Approach** (existing) - Access services via `_fixture.GetService<T>(_testOutputHelper)`

## Constructor injection into test classes (preview)

### Turning it on

Add the attribute once to each test project. It is marked as experimental, so the compiler asks you to acknowledge the
preview by suppressing `XUDI0002`:

```csharp
using Xunit;
using Xunit.Microsoft.DependencyInjection.Attributes;

#pragma warning disable XUDI0002 // Constructor injection is a preview, so turning it on takes this one suppression.
[assembly: EnableConstructorInjection]
#pragma warning restore XUDI0002

// Optional: supplies every test class that has no fixture of its own.
[assembly: AssemblyFixture(typeof(TestProjectFixture))]
```

If a folder contains only test projects, its `Directory.Build.props` can add the attribute to all of them instead:

```xml
<PropertyGroup>
  <NoWarn>$(NoWarn);XUDI0002</NoWarn>
</PropertyGroup>
<ItemGroup>
  <AssemblyAttribute Include="Xunit.Microsoft.DependencyInjection.Attributes.EnableConstructorInjectionAttribute" />
</ItemGroup>
```

### Basic Usage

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

### What a parameter gets

| Parameter | Value |
| --------- | ----- |
| A fixture, `ITestOutputHelper` or `ITestContextAccessor` | Supplied by xUnit.net, as always |
| A registered service, including `IEnumerable<T>`, `ILogger<T>` and `IOptions<T>` | The service, from the scope of the test |
| With `[FromKeyedServices(key)]`, or `[FromKeyedService("key")]` of this library | The keyed service, from the scope of the test |
| `IServiceProvider` | The scope of the test |
| Not registered, with a default value | The default. `IEnumerable<T>` always gets a value, which is empty if nothing is registered |
| Not registered, without a default value, even if it is nullable | The test fails with a message that names the parameter and the fixture |

A service that is registered but cannot be created fails the test, also if the parameter has a default value.

### Which fixture supplies the services

All parameters of a test class come from one fixture derived from `TestBedFixture`. The first rule that matches decides:

1. The `TFixture` of a test class that derives from `TestBed<TFixture>` or `TestBedWithDI<TFixture>`. If the constructor
   takes a fixture derived from `TFixture`, that one.
2. The fixture that the constructor takes, if it takes exactly one.
3. The nearest declared fixture: class (`IClassFixture<T>`), then collection, then assembly.

If the nearest level has several such fixtures, a required service fails the test with a message that says how to choose.

[`[ServiceData]`](README.md#theory-data-from-services) (11.2+), which passes services to the method behind the rows of a
theory, uses the same rules, whether or not constructor injection is turned on.

### Lifetime

The services come from a scope that belongs to the test. Each row of a theory is a test of its own. The scope is disposed
after the test class, so cleanup in the test class can still use the services, and also if the constructor,
`InitializeAsync` or the test fails. A service that fails to dispose fails the test. Fixtures are told that the test
finished (`OnTestFinishedAsync`) after that.

In a class with injected constructor parameters, the whole test uses that scope, whatever `UsePerTestScope` says:

```csharp
public class ConstructorInjectionTestBedTests(TestProjectFixture fixture, IScopedService service)
    : TestBedWithDI<TestProjectFixture>(fixture)
{
    [Inject]
    private IScopedService Property { get; set; } = null!;

    [Fact]
    public void AllServicesOfATestComeFromTheSameScope()
    {
        Assert.Same(service, Property);
        Assert.Same(service, GetService<IScopedService>());
    }
}
```

`GetScopedService<T>()` still creates a new scope for every call, and methods called on the fixture itself do not change.

### Limitations

- This is a preview: it may change in any 11.x release.
- It is tested with xunit.v3 4.0.0 and 4.0.4, and with xRetry.v3, Xunit.StaFact and Xunit.Combinatorial.
- Xunit.StaFact does not tell fixtures when a test has finished, only when its test case has. The scopes of its retries,
  and of theory rows with `DisableDiscoveryEnumeration`, are therefore separate but disposed together at the end.
- If a test times out while its services are still being created, their scope is disposed with the fixture.
- It does not support Native AOT, where xUnit.net creates test classes in a different way.
- It wraps xUnit.net's `TypeActivator.Current`. Another extension can wrap that as well, but one that replaces it without
  calling the previous activator turns constructor injection off. Tests then fail with xUnit.net's message that
  constructor parameters "did not have matching fixture data".
- Only test classes are injected into. For the constructor of a fixture, nothing changes.

## Property Injection with TestBedWithDI

### Basic Usage

Inherit from `TestBedWithDI<TFixture>` instead of `TestBed<TFixture>` and use the `[Inject]` attribute on properties:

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

### Accepting Only the Fixture (10.2+)

The output helper parameter is optional. `TestBedWithDI<TFixture>(TFixture fixture)` takes it from
`TestContext.Current`:

```csharp
public class MinimalConstructorTests(TestProjectFixture fixture) : TestBedWithDI<TestProjectFixture>(fixture)
{
    [Inject]
    private ICalculator? Calculator { get; set; }

    [Fact]
    public void PropertiesAreInjected() => Assert.NotNull(Calculator);
}
```

### Required Properties (10.2+)

From 12.0, creating a test class with an `[Inject]` property whose service cannot be resolved throws an
`InvalidOperationException` that names the property, the service type and the fixture. With `Required = false` the
property is left `null`, as it was by default in 11.x:

```csharp
[Inject]
private ICalculator Calculator { get; set; } = null!;

[Inject(Required = false)]
private IUnregisteredService? Service { get; set; }
```

### Keyed Services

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
        // Arrange - keyed services are already injected via properties
        Assert.NotNull(PorscheCarMaker);
        Assert.NotNull(ToyotaCarMaker);

        // Assert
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

`GetScopedService<T>()` resolves from a new scope on every call; the scope is disposed when the test finishes.

`[Inject]` properties and the other two methods use the scope of the test, so tests do not share scoped services.
A fixture can override `UsePerTestScope` to return `false`, so that they use its root container, as in 11.x. See
[A scope for each test](README.md#a-scope-for-each-test).

```csharp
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
```

## Common mistakes

- **`[Inject]` on a field.** The attribute applies to properties only, so this does not compile.
- **A get-only property.** The property needs a setter (any accessibility, for example `private set`).
  A property without one is skipped, although it is required (`XUDI1001`).
- **Deriving from `TestBed<TFixture>`.** Only `TestBedWithDI<TFixture>` processes `[Inject]`. With
  `TestBed<TFixture>` the attribute is ignored and the property is never set (`XUDI1002`).

From 11.1 the package's analyzers report the last two while you type. See [Compile-time diagnostics](DIAGNOSTICS.md).

<a id="factory-based-constructor-injection-experimental"></a>

## Factory-created service objects (Experimental)

`TestBedFactoryFixture.CreateTestInstance<T>` creates service objects with constructor injection from the
fixture's container, plus any extra arguments you pass, much like `ActivatorUtilities.CreateInstance`. It
does not create test classes. For those, use
[constructor injection](#constructor-injection-into-test-classes-preview).

### Setup

The classes that `CreateTestInstance<T>` creates do not have to be registered; their constructor
parameters do. They come from the fixture's root container, which refuses scoped services from 12.0. Pass those as extra
arguments, for example `_fixture.CreateTestInstance<T>(_testOutputHelper, _fixture.GetScopedService<IMyScopedService>()!)`.

```csharp
public class FactoryTestProjectFixture : TestBedFactoryFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration? configuration)
        => services
        .AddTransient<ICalculator, Calculator>()
        .AddKeyedTransient<ICarMaker, Porsche>("Porsche")
        .AddKeyedTransient<ICarMaker, Toyota>("Toyota")
        .Configure<Services.Options>(config => configuration?.GetSection("Options").Bind(config));

    protected override IEnumerable<TestAppSettings> GetTestAppSettings()
    {
        yield return new() { Filename = "appsettings.json", IsOptional = false };
    }
}
```

### Usage

```csharp
public class FactoryConstructorInjectionTests : TestBed<FactoryTestProjectFixture>
{
    public FactoryConstructorInjectionTests(ITestOutputHelper testOutputHelper, FactoryTestProjectFixture fixture)
        : base(testOutputHelper, fixture)
    {
    }

    [Fact]
    public async Task TestSimpleConstructorInjectionViaFactory()
    {
        // Arrange - Test without keyed services first
        var simpleService = _fixture.CreateTestInstance<SimpleService>(_testOutputHelper);

        // Act
        var result = await simpleService.CalculateAsync(10, 5);
        var rate = simpleService.GetRate();

        // Assert
        var expected = rate * (10 + 5);
        Assert.Equal(expected, result);
    }
}
```

### Service Class with Constructor Injection

```csharp
public class SimpleService
{
    private readonly ICalculator _calculator;
    private readonly Services.Options _options;

    public SimpleService(ICalculator calculator, IOptions<Services.Options> options)
    {
        _calculator = calculator ?? throw new ArgumentNullException(nameof(calculator));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
    }

    public async Task<int> CalculateAsync(int x, int y)
    {
        return await _calculator.AddAsync(x, y);
    }

    public int GetRate() => _options.Rate;
}
```

### Keyed Services in Factory Pattern

Use the `[FromKeyedService("key")]` attribute for keyed service constructor parameters:

```csharp
public class CalculatorService
{
    private readonly ICalculator _calculator;
    private readonly Options _options;
    private readonly ICarMaker _porsche;
    private readonly ICarMaker _toyota;

    internal CalculatorService(
        ICalculator calculator,
        IOptions<Options> options,
        [FromKeyedService("Porsche")] ICarMaker porsche,
        [FromKeyedService("Toyota")] ICarMaker toyota)
    {
        _calculator = calculator ?? throw new ArgumentNullException(nameof(calculator));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _porsche = porsche ?? throw new ArgumentNullException(nameof(porsche));
        _toyota = toyota ?? throw new ArgumentNullException(nameof(toyota));
    }

    public async Task<int> CalculateAsync(int x, int y)
    {
        return await _calculator.AddAsync(x, y);
    }

    public string GetPorscheInfo() => $"Manufacturer: {_porsche.Manufacturer}";
    public string GetToyotaInfo() => $"Manufacturer: {_toyota.Manufacturer}";
    public int GetRate() => _options.Rate;
}
```

## Backward Compatibility

The new approaches are additive, so existing code continues to work. [Version 12.0](README.md#migrating-to-120) has
changed some defaults, which can make existing tests fail:

- `TestBed<TFixture>` continues to work as before
- `_fixture.GetService<T>(_testOutputHelper)` methods work as before, except for scoped services
- Existing test classes require no changes. Turning on constructor injection changes one thing for them: an optional
  constructor parameter whose service is registered gets that service instead of its default

## Migration Path

You can migrate existing tests gradually:

1. **Option 1**: Keep using `TestBed<TFixture>` with existing fixture methods
2. **Option 2**: Change to `TestBedWithDI<TFixture>` and use `[Inject]` properties for new dependencies while keeping existing fixture method calls
3. **Option 3**: Fully migrate to property injection for cleaner test code
4. **Option 4** (preview): Turn on constructor injection and add services to the constructor of a test class, with or without a base class

## Benefits

### Property Injection Approach
- ✅ Clean, declarative syntax
- ✅ No need to pass `_testOutputHelper` around
- ✅ Dependencies available immediately in test methods
- ✅ Full support for regular and keyed services
- ✅ Maintains all existing fixture capabilities
- ✅ Works perfectly with xUnit lifecycle

### Factory Approach
- ✅ Constructor injection for the service objects it creates
- ✅ Works for regular services and additional parameters
- ⚠️ Keyed services support is experimental
- ⚠️ More complex setup required

## Recommendation

Use the **Property Injection with TestBedWithDI** approach for most scenarios as it provides the cleanest developer experience while maintaining full compatibility with the existing framework.