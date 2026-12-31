namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

// The class before the migration uses overloads that are deprecated in 12.0.
#pragma warning disable XUDI0001

/// <summary>Before the migration: each test asks the fixture for its services.</summary>
public class LocatorTests : TestBed<TestProjectFixture>
{
    public LocatorTests(ITestOutputHelper testOutputHelper, TestProjectFixture fixture)
        : base(testOutputHelper, fixture)
    {
    }

    [Fact]
    public async Task AddsAndMultipliesByTheRate()
    {
        var calculator = _fixture.GetService<ICalculator>(_testOutputHelper)!;

        Assert.Equal(30, await calculator.AddAsync(1, 2)); // (1 + 2) * the Rate of 10 in appsettings.json
    }

    [Fact]
    public void FindsTheCarMaker()
    {
        var porsche = _fixture.GetKeyedService<ICarMaker>("Porsche", _testOutputHelper)!;

        Assert.Equal("Porsche", porsche.Manufacturer);
    }
}

#pragma warning restore XUDI0001

/// <summary>After the migration to <c>[Inject]</c>: the class declares its services once.</summary>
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

/// <summary>After the migration to constructor injection, which is a preview.</summary>
public class MigratedToConstructorInjectionTests(ICalculator calculator, [FromKeyedServices("Porsche")] ICarMaker porsche)
    : IClassFixture<TestProjectFixture>
{
    [Fact]
    public async Task AddsAndMultipliesByTheRate() => Assert.Equal(30, await calculator.AddAsync(1, 2));

    [Fact]
    public void FindsTheCarMaker() => Assert.Equal("Porsche", porsche.Manufacturer);
}
