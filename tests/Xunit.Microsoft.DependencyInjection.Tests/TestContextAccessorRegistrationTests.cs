namespace Xunit.Microsoft.DependencyInjection.Tests;

public class TestContextAccessorRegistrationTests
{
    [Fact]
    public async Task DefaultRegistration_IsXunitsOwnAccessor()
    {
        await using var fixture = new ServicesFixture();

        Assert.Same(Xunit.v3.TestContextAccessor.Instance, fixture.GetService<ITestContextAccessor>());
    }

    [Fact]
    public async Task UserRegistration_Wins()
    {
        await using var fixture = new OwnAccessorFixture();

        var accessors = fixture.GetServiceProvider().GetServices<ITestContextAccessor>();

        Assert.IsType<OwnAccessor>(Assert.Single(accessors));
    }

    private sealed class OwnAccessor : ITestContextAccessor
    {
        public ITestContext Current => TestContext.Current;
    }

    private sealed class OwnAccessorFixture : TestBedFixture
    {
        protected override void AddServices(IServiceCollection services, IConfiguration configuration)
            => services.AddSingleton<ITestContextAccessor, OwnAccessor>();
    }
}
