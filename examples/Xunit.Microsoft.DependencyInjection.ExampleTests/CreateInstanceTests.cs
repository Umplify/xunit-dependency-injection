namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>
/// Creates objects that are not registered themselves. <see cref="ActivatorUtilities"/> takes the constructor parameters
/// from a scope of the fixture, and from the arguments that the test passes.
/// </summary>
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
    public async Task KeyedServicesNeedTheAttributeOfTheContainer()
    {
        await using var scope = _fixture.GetAsyncScope();
        // Its constructor has [FromKeyedServices("Porsche")] and [FromKeyedServices("Toyota")]
        var calculatorService = ActivatorUtilities.CreateInstance<CalculatorService>(scope.ServiceProvider);

        Assert.Equal("Manufacturer: Porsche", calculatorService.GetPorscheInfo());
        Assert.Equal("Manufacturer: Toyota", calculatorService.GetToyotaInfo());
    }

    [Fact]
    public async Task ArgumentsSupplyWhatTheContainerDoesNotHave()
    {
        await using var scope = _fixture.GetAsyncScope();
        var report = ActivatorUtilities.CreateInstance<CalculationReport>(scope.ServiceProvider, "test-data", _testOutputHelper);

        await report.WriteAsync(1, 2);

        Assert.Contains("test-data: 30", _testOutputHelper.Output);
    }

    [Fact]
    public async Task ScopedServicesAreSharedWithinTheScope()
    {
        await using var scope = _fixture.GetAsyncScope();

        var first = ActivatorUtilities.CreateInstance<NeedsScopedService>(scope.ServiceProvider);
        var second = ActivatorUtilities.CreateInstance<NeedsScopedService>(scope.ServiceProvider);

        Assert.Same(first.Service, second.Service);
    }
}

/// <summary>Needs a service, and two values that the container does not have.</summary>
public class CalculationReport(ICalculator calculator, string title, ITestOutputHelper output)
{
    public async Task WriteAsync(int x, int y) => output.WriteLine($"{title}: {await calculator.AddAsync(x, y)}");
}

public class NeedsScopedService(IScopedService service)
{
    public IScopedService Service { get; } = service;
}
