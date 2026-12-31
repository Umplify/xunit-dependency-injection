using Microsoft.Extensions.Options;
using Options = Xunit.Microsoft.DependencyInjection.ExampleTests.Services.Options;

namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>
/// Example showing <c>[ServiceData]</c>: the rows of a theory come from a method whose parameters are services of the
/// fixture.
/// </summary>
public class ServiceDataTests(TestProjectFixture fixture) : TestBedWithDI<TestProjectFixture>(fixture)
{
    [Inject(Required = true)]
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
