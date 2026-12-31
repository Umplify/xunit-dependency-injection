<a id="constructor-dependency-injection"></a>

# Constructor injection

This page has two parts:

- [Constructor injection into test classes](#constructor-injection-into-test-classes-preview), a preview
- [Creating service objects with constructor injection](#creating-service-objects-with-constructor-injection), for classes
  that are not registered

Properties with `[Inject]` are property injection, which the README describes under
[Property injection](README.md#property-injection). Unlike constructor injection it is not a preview. Test classes that get
their services from the fixture keep working next to both. [MIGRATION.md](MIGRATION.md#from-the-locator-pattern-to-injection)
shows how to change them.

## Constructor injection into test classes (preview)

A test class takes its services as constructor parameters. It needs no base class. This was added in 11.1.0.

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

### Basic usage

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

[`[ServiceData]`](README.md#theory-data-from-services), which passes services to the method behind the rows of a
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

- This is a preview: it may change in a minor release until it is declared stable.
- It is tested with xunit.v3 4.0.0 and 4.0.4, and with xRetry.v3, Xunit.StaFact and Xunit.Combinatorial.
- Xunit.StaFact does not tell fixtures when a test has finished, only when its test case has. The scopes of its retries,
  and of theory rows with `DisableDiscoveryEnumeration`, are therefore separate but disposed together at the end.
- If a test times out while its services are still being created, their scope is disposed with the fixture.
- It does not support Native AOT, where xUnit.net creates test classes in a different way.
- It wraps xUnit.net's `TypeActivator.Current`. Another extension can wrap that as well, but one that replaces it without
  calling the previous activator turns constructor injection off. Tests then fail with xUnit.net's message that
  constructor parameters "did not have matching fixture data".
- Only test classes are injected into. For the constructor of a fixture, nothing changes.
- Turning it on changes one thing for existing test classes: an optional constructor parameter whose service is registered
  gets that service instead of its default.

<a id="factory-based-constructor-injection-experimental"></a>
<a id="factory-created-service-objects-experimental"></a>

## Creating service objects with constructor injection

`ActivatorUtilities.CreateInstance<T>` of Microsoft.Extensions.DependencyInjection creates an object whose class does not
have to be registered. Its constructor parameters come from the container, and from the arguments you pass. For test
classes, use [constructor injection](#constructor-injection-into-test-classes-preview).

`TestBedFactoryFixture.CreateTestInstance<T>`, which did this before, is deprecated.
[MIGRATION.md](MIGRATION.md#replacing-testbedfactoryfixture) describes how to replace it.

### Usage

Any fixture derived from `TestBedFixture` can supply the services. Use a scope, so that the object can also have scoped
services, and keep the scope as long as you use the object:

```csharp
public class CreateInstanceTests(TestProjectFixture fixture) : TestBed<TestProjectFixture>(fixture)
{
    [Fact]
    public async Task ConstructorParametersComeFromTheContainer()
    {
        await using var scope = _fixture.GetAsyncScope();
        var simpleService = ActivatorUtilities.CreateInstance<SimpleService>(scope.ServiceProvider);

        var result = await simpleService.CalculateAsync(10, 5);

        Assert.Equal(simpleService.GetRate() * (10 + 5), result);
    }

    [Fact]
    public async Task ArgumentsSupplyWhatTheContainerDoesNotHave()
    {
        await using var scope = _fixture.GetAsyncScope();
        var report = ActivatorUtilities.CreateInstance<CalculationReport>(scope.ServiceProvider, "test-data", _testOutputHelper);

        await report.WriteAsync(1, 2);

        Assert.Contains("test-data: 30", _testOutputHelper.Output);
    }
}

/// <summary>Needs a service, and two values that the container does not have.</summary>
public class CalculationReport(ICalculator calculator, string title, ITestOutputHelper output)
{
    public async Task WriteAsync(int x, int y) => output.WriteLine($"{title}: {await calculator.AddAsync(x, y)}");
}
```

### A class that takes services

`SimpleService` is an ordinary class, which is not registered:

```csharp
public class SimpleService
{
    private readonly ICalculator _calculator;
    private readonly Options _options;

    public SimpleService(ICalculator calculator, IOptions<Options> options)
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

### Keyed services in created objects

Use the container's own `[FromKeyedServices("key")]` attribute for keyed service constructor parameters.
`ActivatorUtilities` ignores the `[FromKeyedService("key")]` of this library. The constructor must be public:

```csharp
public class CalculatorService
{
    private readonly ICalculator _calculator;
    private readonly Options _options;
    private readonly ICarMaker _porsche;
    private readonly ICarMaker _toyota;

    public CalculatorService(
        ICalculator calculator,
        IOptions<Options> options,
        [FromKeyedServices("Porsche")] ICarMaker porsche,
        [FromKeyedServices("Toyota")] ICarMaker toyota)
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
