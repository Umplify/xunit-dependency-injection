#pragma warning disable XUDI0002 // Constructor injection is a preview
[assembly: EnableConstructorInjection]
#pragma warning restore XUDI0002

namespace Xunit.Microsoft.DependencyInjection.AspNetCore.Tests;

public class ConstructorInjectionTests(IGreeter greeter, ScopedService service, ConstructorInjectionTests.Fixture fixture)
    : IClassFixture<ConstructorInjectionTests.Fixture>
{
    [Fact]
    public async Task Parameters_AreServicesOfTheApplication()
    {
        Assert.Same(fixture.GetService<IGreeter>(), greeter);
        Assert.Equal(greeter.Greet(), await fixture.CreateClient().GetStringAsync("/", TestContext.Current.CancellationToken));
        Assert.NotEqual(Guid.Empty, service.Id);
    }

    public class Fixture : TestBedWebApplicationFixture<Program>
    {
        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services.AddSingleton<IGreeter>(new FakeGreeter());
    }
}
