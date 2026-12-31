<a id="constructor-dependency-injection"></a>

# Property injection and factory-created services

This document describes property injection into test classes and the factory fixture that creates service objects. Both are fully backward compatible with the existing fixture-based approach.

Constructor injection into test classes is not available. It is planned in [#365](https://github.com/Umplify/xunit-dependency-injection/issues/365).

## Overview

The framework now supports two approaches for dependency injection:

1. **Traditional Fixture-Based Approach** (existing) - Access services via `_fixture.GetService<T>(_testOutputHelper)`
2. **Property Injection** - Set `[Inject]` properties on the test class while it is being constructed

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

An `[Inject]` property whose service cannot be resolved is left `null`. With `Required = true`,
creating the test class throws an `InvalidOperationException` that names the property, the service
type and the fixture:

```csharp
[Inject(Required = true)]
private ICalculator? Calculator { get; set; }

[Inject("Porsche", Required = true)]
private ICarMaker? Porsche { get; set; }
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

`[Inject]` properties and the other two methods use the fixture's root container, so tests share scoped services.
From 11.1 a fixture can override `UsePerTestScope` (preview) to give each test its own scope. See
[A scope for each test](README.md#a-scope-for-each-test-preview).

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
  A property without one is skipped, even with `Required = true` (`XUDI1001`).
- **Deriving from `TestBed<TFixture>`.** Only `TestBedWithDI<TFixture>` processes `[Inject]`. With
  `TestBed<TFixture>` the attribute is ignored and the property is never set (`XUDI1002`).

From 11.1 the package's analyzers report the last two while you type. See [Compile-time diagnostics](DIAGNOSTICS.md).

<a id="factory-based-constructor-injection-experimental"></a>

## Factory-created service objects (Experimental)

`TestBedFactoryFixture.CreateTestInstance<T>` creates service objects with constructor injection from the
fixture's container, plus any extra arguments you pass, much like `ActivatorUtilities.CreateInstance`. It
does not create test classes: constructor injection into test classes is not available and is planned in
[#365](https://github.com/Umplify/xunit-dependency-injection/issues/365).

### Setup

The classes that `CreateTestInstance<T>` creates do not have to be registered; their constructor
parameters do.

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

All existing code continues to work unchanged. The new approaches are additive:

- `TestBed<TFixture>` continues to work as before
- `_fixture.GetService<T>(_testOutputHelper)` methods work as before
- Existing test classes require no changes

## Migration Path

You can migrate existing tests gradually:

1. **Option 1**: Keep using `TestBed<TFixture>` with existing fixture methods
2. **Option 2**: Change to `TestBedWithDI<TFixture>` and use `[Inject]` properties for new dependencies while keeping existing fixture method calls
3. **Option 3**: Fully migrate to property injection for cleaner test code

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