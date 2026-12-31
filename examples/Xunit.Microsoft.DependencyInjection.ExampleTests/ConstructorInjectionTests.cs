using Microsoft.Extensions.Options;
using Options = Xunit.Microsoft.DependencyInjection.ExampleTests.Services.Options;

namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>
/// Example showing constructor injection into a test class. It needs no base class and no fixture: the services come
/// from the assembly fixture that is declared in <c>ConstructorInjectionSetup.cs</c>.
/// </summary>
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
