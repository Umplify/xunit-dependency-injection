# Examples

These examples come from the
[examples project](https://github.com/Umplify/xunit-dependency-injection/tree/main/examples/Xunit.Microsoft.DependencyInjection.ExampleTests),
whose tests the build pipelines run. The [README](README.md) explains the features. This page only shows them in use.

- [Setup](#setup)
- [Property injection](#property-injection)
- [Constructor injection](#constructor-injection)
- [Configuration and user secrets](#configuration-and-user-secrets)
- [Service lifetimes](#service-lifetimes)
- [Theory data from services](#theory-data-from-services)
- [Options and factories](#options-and-factories)
- [Asynchronous setup](#asynchronous-setup)
- [Validating the container](#validating-the-container)
- [Logging to the test output](#logging-to-the-test-output)
- [Creating objects with constructor injection](#creating-objects-with-constructor-injection)
- [Test order](#test-order)
- [Generic host](#generic-host)
- [ASP.NET Core application](#aspnet-core-application)
- [Fixture lifecycle notifications](#fixture-lifecycle-notifications)
- [Older APIs](#older-apis)

## Setup

The smallest setup is the [quick start of the README](README.md#quick-start). Most examples below use this fixture instead
(`Fixtures/TestProjectFixture.cs`):

```csharp
public class TestProjectFixture : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services
        // Transient services - new instance for each injection
        .AddTransient<ICalculator, Calculator>()
        .AddTransient<ITransientService, TransientService>()
        .AddKeyedTransient<ICarMaker, Porsche>("Porsche")
        .AddKeyedTransient<ICarMaker, Toyota>("Toyota")

        // Scoped services - same instance within a scope (test)
        .AddScoped<IScopedService, ScopedService>()

        // Singleton services - same instance for all tests that use this fixture instance
        .AddSingleton<ISingletonService, SingletonService>()

        // Register Func<T> factories for all services
        .AddTransient<Func<ICalculator>>(provider => () => provider.GetService<ICalculator>()!)
        .AddTransient<Func<ITransientService>>(provider => () => provider.GetService<ITransientService>()!)
        .AddTransient<Func<IScopedService>>(provider => () => provider.GetService<IScopedService>()!)
        .AddTransient<Func<ISingletonService>>(provider => () => provider.GetService<ISingletonService>()!)

        // Configure options
        .Configure<Options>(config => configuration.GetSection("Options").Bind(config))
        .Configure<SecretValues>(config => configuration.GetSection(nameof(SecretValues)).Bind(config));

    protected override IEnumerable<TestAppSettings> GetTestAppSettings()
    {
        yield return new() { Filename = "appsettings.json", IsOptional = false };
    }

    protected override void AddUserSecrets(IConfigurationBuilder configurationBuilder)
        => configurationBuilder.AddUserSecrets<TestProjectFixture>();
}
```

It reads this `appsettings.json`, which is copied to the output folder:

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

The calculator depends on the options and on a logger:

```csharp
public class Calculator(ILogger<Calculator> logger, IOptions<Options> option) : ICalculator
{
    private readonly Options _option = option.Value;
    private readonly ILogger<Calculator> _logger = logger;

    public Task<int> AddAsync(int x, int y)
    {
        var result = (x + y) * _option.Rate;
        _logger.LogInformation("The result is {@Result}", result);
        return Task.FromResult(result);
    }
}
```

## Property injection

`PropertyInjectionTests.cs`, with services, options and keyed services:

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

A service is required by default. `Required = false` leaves the property `null` instead (`RequiredInjectionTests.cs`):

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

## Constructor injection

This is a preview. [CONSTRUCTOR_INJECTION.md](CONSTRUCTOR_INJECTION.md#constructor-injection-into-test-classes-preview) has
the rules.

### Turning it on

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

### From an assembly fixture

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

### From a class fixture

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

### From a collection fixture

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

## Configuration and user secrets

The fixture above loads `appsettings.json` and user secrets. This test reads them as options (`UserSecretTests.cs`):

```csharp
public class UserSecretTests(ITestOutputHelper testOutputHelper, TestProjectFixture fixture) : TestBed<TestProjectFixture>(testOutputHelper, fixture)
{
    [Fact]
    public void TestSecretValues()
    {
        var secretValues = _fixture.GetService<IOptions<SecretValues>>()!.Value;
        Assert.NotEmpty(secretValues?.Secret1 ?? string.Empty);
    }
}
```

The secrets are in this form. *Manage User Secrets* in the menu of the project in Visual Studio opens the file:

```json
{
  "SecretValues": {
    "Secret1": "secret1value",
    "Secret2": "secret2value"
  }
}
```

`ConfigurationPrecedenceTests.cs` shows which source wins, with an in-memory source in place of user secrets. This fixture
goes back to the order of 11.x, in which JSON files override user secrets:

```csharp
public class LegacyConfigurationPrecedenceFixture : ConfigurationPrecedenceFixture
{
    protected override bool UseStandardConfigurationPrecedence => false;
}
```

## Service lifetimes

A transient service is a new instance each time (`TransientServiceTests.cs`), and a singleton is the same one for all tests
that share the fixture instance (`SingletonServiceTests.cs`).

A scoped service is the same instance within a test, because [each test has its own scope](README.md#a-scope-for-each-test)
(`PerTestScopeTests.cs`):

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

Every `GetScopedService<T>()` call creates its own scope (`ScopedServiceLifetimeTests.cs`):

```csharp
public class ScopedServiceLifetimeTests(ITestOutputHelper testOutputHelper, ScopedLifetimeFixture fixture)
    : TestBedWithDI<ScopedLifetimeFixture>(testOutputHelper, fixture)
{
    [Fact]
    public void EachCallReturnsAServiceFromItsOwnScope()
        => Assert.NotSame(
            GetScopedService<DisposableScopedService>(),
            _fixture.GetScopedService<DisposableScopedService>());
}
```

To let all tests share the scoped services instead, as in 11.x, turn the scopes off:

```csharp
public class SharedScopeFixture : PerTestScopeFixture
{
    protected override bool UsePerTestScope => false;
}
```

## Theory data from services

The rows of a theory come from a method that takes services as parameters (`ServiceDataTests.cs`). The README has
[the details](README.md#theory-data-from-services).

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

## Options and factories

Options come as `IOptions<T>`, `IOptionsSnapshot<T>` or `IOptionsMonitor<T>`. `TestProjectFixture` also registers a
`Func<ICalculator>`, which creates several instances in one test (`AdvancedDependencyInjectionTests.cs`):

```csharp
public class AdvancedDependencyInjectionTests(ITestOutputHelper testOutputHelper, TestProjectFixture fixture) : TestBedWithDI<TestProjectFixture>(testOutputHelper, fixture)
{
    [Inject]
    private IOptions<Options>? Options { get; set; }

    [Inject]
    private IOptionsSnapshot<Options>? OptionsSnapshot { get; set; }

    [Inject]
    private IOptionsMonitor<Options>? OptionsMonitor { get; set; }

    [Fact]
    public void TestIOptionsPatterns()
    {
        // Arrange & Assert - All options patterns should be available
        Assert.NotNull(Options);
        Assert.NotNull(OptionsSnapshot);
        Assert.NotNull(OptionsMonitor);

        // IOptions<T> - Singleton, same configuration throughout app lifetime
        Assert.NotNull(Options.Value);
        Assert.True(Options.Value.Rate > 0);

        // IOptionsSnapshot<T> - Scoped, allows for configuration changes per request/scope
        Assert.NotNull(OptionsSnapshot.Value);
        Assert.Equal(Options.Value.Rate, OptionsSnapshot.Value.Rate);

        // IOptionsMonitor<T> - Singleton, supports configuration change notifications
        Assert.NotNull(OptionsMonitor.CurrentValue);
        Assert.Equal(Options.Value.Rate, OptionsMonitor.CurrentValue.Rate);
    }

    [Fact]
    public void TestFuncTPatternWithCalculator()
    {
        // Arrange - Create Func<ICalculator> factory
        var calculatorFactory = GetService<Func<ICalculator>>();
        Assert.NotNull(calculatorFactory);

        // Act - Create calculators through factory
        var calc1 = calculatorFactory();
        var calc2 = calculatorFactory();

        // Assert - Should create new transient instances each time
        Assert.NotNull(calc1);
        Assert.NotNull(calc2);
        Assert.NotSame(calc1, calc2); // Different instances for transient service
    }
}
```

## Asynchronous setup

`InitializeAsyncCore()` runs before the container is built, so `AddServices` can use its results
([more](FIXTURES.md#asynchronous-setup)). The fixture is `Fixtures/AsyncInitFixture.cs`, and this is `AsyncInitTests.cs`:

```csharp
public class AsyncInitTests(ITestOutputHelper testOutputHelper, AsyncInitFixture fixture)
    : TestBed<AsyncInitFixture>(testOutputHelper, fixture)
{
    [Fact]
    public void ValueProducedDuringInitializationIsRegisteredInTheContainer()
    {
        var options = _fixture.GetService<AsyncInitOptions>();

        Assert.NotNull(options);
        Assert.Equal("Server=initialized-async", options.ConnectionString);
    }
}
```

`SharedSetupTests.cs` shows how several test classes
[share what is expensive to set up](FIXTURES.md#sharing-setup-between-test-classes).

## Validating the container

By default the root container and singletons cannot use a scoped service. The message says what to do instead
(`ScopeValidationTests.cs`):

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

This fixture also checks all registrations when the container is built (`ServiceProviderOptionsTests.cs`):

```csharp
public class ValidatingFixture : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddScoped<IScopedService, ScopedService>();

    protected override ServiceProviderOptions? GetServiceProviderOptions()
        => new() { ValidateScopes = true, ValidateOnBuild = true };
}
```

## Logging to the test output

`OutputLoggerOptionsTests.cs` uses a fixture that [sets the logger options](FIXTURES.md#logger-options):

```csharp
var logger = _fixture.GetService<ILogger<OutputLoggerOptionsTests>>()!;

using (logger.BeginScope("order {OrderId}", 42))
using (logger.BeginScope("payment"))
{
    logger.LogWarning("declined"); // Warning => order 42 => payment : declined :: <UTC time>
}
```

A service can also write to the output of the running test itself (`TestContextAccessorTests.cs`):

```csharp
public class OutputWritingGateway(ITestContextAccessor testContextAccessor)
{
    public void Charge(string orderId)
        => testContextAccessor.Current.TestOutputHelper?.WriteLine($"charging {orderId}");
}
```

## Creating objects with constructor injection

`ActivatorUtilities` creates objects whose class is not registered (`CreateInstanceTests.cs`).
[CONSTRUCTOR_INJECTION.md](CONSTRUCTOR_INJECTION.md#creating-service-objects-with-constructor-injection) also shows keyed
services.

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

## Test order

`TestOrderingTests.cs` checks the order of execution. See [Running tests in order](README.md#running-tests-in-order).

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

## Generic host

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

`HostFixtureTests.cs` also shows that hosted services stop with the fixture. [HOST_FIXTURES.md](HOST_FIXTURES.md#generic-host)
has the order of configuration sources and the differences from the application.

## ASP.NET Core application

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

[HOST_FIXTURES.md](HOST_FIXTURES.md#aspnet-core) describes the configuration, how to refer to `Program`, and the limits.

## Fixture lifecycle notifications

`Fixtures/LifecycleAwareFixture.cs` is told when a test class starts and finishes.
[XUNIT_V4.md](XUNIT_V4.md#fixtures-can-hook-the-test-lifecycle) shows it. The test is in `LifecycleNotificationTests.cs`:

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

## Older APIs

A test class derived from `TestBed<TFixture>` asks the fixture for its services (`CalculatorTests.cs`,
`KeyedServicesTests.cs`):

```csharp
public class CalculatorTests : TestBed<TestProjectFixture>
{
    private readonly Options _options;

    public CalculatorTests(ITestOutputHelper testOutputHelper, TestProjectFixture fixture)
        : base(testOutputHelper, fixture) => _options = _fixture.GetService<IOptions<Options>>()!.Value;

    [Theory]
    [InlineData(1, 2)]
    public async Task TestServiceAsync(int x, int y)
    {
        var calculator = _fixture.GetService<ICalculator>()!;
        var calculatedValue = await calculator.AddAsync(x, y);
        var expected = _options.Rate * (x + y);
        Assert.Equal(expected, calculatedValue);
    }
}
```

```csharp
public class KeyedServicesTests(ITestOutputHelper testOutputHelper, TestProjectFixture fixture) : TestBed<TestProjectFixture>(testOutputHelper, fixture)
{
    [Theory]
    [InlineData(nameof(Porsche))]
    [InlineData(nameof(Toyota))]
    public void GetKeyedService(string key)
    {
        var carMaker = _fixture.GetKeyedService<ICarMaker>(key)!;
        Assert.Equal(key, carMaker.Manufacturer);
    }
}
```

This is still supported. [MIGRATION.md](MIGRATION.md#from-the-locator-pattern-to-injection) shows how to change such classes to
injection. The overloads that take an output helper, and `TestBedFactoryFixture`, are
[deprecated](MIGRATION.md#deprecated-apis). They are only used in `DeprecatedApiTests.cs`, and in the class before its migration
in `LocatorMigrationTests.cs`.
