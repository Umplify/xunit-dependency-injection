namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

// Silences only the deprecations of this library, and only in this file.
#pragma warning disable XUDI0001

/// <summary>
/// The APIs that are deprecated in 12.0 and planned to be removed in 13.0. They still work. For what to use instead, see
/// <see cref="MinimalConstructorTests"/> and <see cref="CreateInstanceTests"/>.
/// </summary>
public class DeprecatedApiTests(ITestOutputHelper testOutputHelper, DeprecatedFactoryFixture fixture)
    : TestBed<DeprecatedFactoryFixture>(testOutputHelper, fixture)
{
    [Fact]
    public async Task FixtureMethodsWithAnOutputHelper()
    {
        Assert.Same(_fixture.GetServiceProvider(), _fixture.GetServiceProvider(_testOutputHelper));
        Assert.NotNull(_fixture.GetService<ICalculator>(_testOutputHelper));
        Assert.IsType<Porsche>(_fixture.GetKeyedService<ICarMaker>("Porsche", _testOutputHelper));
        Assert.NotNull(_fixture.GetScopedService<IScopedService>(_testOutputHelper));

        await using var scope = _fixture.GetAsyncScope(_testOutputHelper);
        Assert.NotNull(scope.ServiceProvider.GetService<IScopedService>());
    }

    [Fact]
    public void CreateTestInstance()
    {
        var service = _fixture.CreateTestInstance<ServiceForTheFactory>(_testOutputHelper, "test-data");

        Assert.Equal("Porsche", service.CarMaker.Manufacturer);
        Assert.Equal("test-data", service.Data);
        Assert.Same(_testOutputHelper, service.Output);
    }
}

public class DeprecatedFactoryFixture : TestBedFactoryFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services
            .AddTransient<ICalculator, Calculator>()
            .AddKeyedTransient<ICarMaker, Porsche>("Porsche")
            .AddScoped<IScopedService, ScopedService>()
            .Configure<Options>(options => options.Rate = 10);
}

#pragma warning restore XUDI0001

/// <summary>
/// Works only with <c>CreateTestInstance</c>: <see cref="ActivatorUtilities"/> needs a public constructor and
/// <see cref="FromKeyedServicesAttribute"/>.
/// </summary>
public class ServiceForTheFactory
{
    internal ServiceForTheFactory([FromKeyedService("Porsche")] ICarMaker carMaker, string data, ITestOutputHelper output)
    {
        CarMaker = carMaker;
        Data = data;
        Output = output;
    }

    public ICarMaker CarMaker { get; }

    public string Data { get; }

    public ITestOutputHelper Output { get; }
}
