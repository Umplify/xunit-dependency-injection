namespace Xunit.Microsoft.DependencyInjection.ExampleTests.Fixtures;

public class TestContextAccessorFixture : TestBedFixture
{
    // ITestContextAccessor is not registered here: TestBedFixture registers it.
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton<OutputWritingGateway>();
}
