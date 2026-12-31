# Xunit.Microsoft.DependencyInjection.AspNetCore

Runs an ASP.NET Core application in memory for your xUnit.net tests, with `WebApplicationFactory<TProgram>` behind a
fixture of [Xunit.Microsoft.DependencyInjection](https://www.nuget.org/packages/Xunit.Microsoft.DependencyInjection/).
Tests send requests to the application, and `[Inject]` gives them the same services that its endpoints use.

```bash
dotnet add package Xunit.Microsoft.DependencyInjection.AspNetCore
```

```csharp
public class ShopFixture : TestBedWebApplicationFixture<Program>
{
    // Runs after the registrations of the application, so what is registered here replaces them.
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton<IPaymentGateway, FakePaymentGateway>();
}

public class OrderTests(ShopFixture fixture) : TestBedWithDI<ShopFixture>(fixture)
{
    [Inject(Required = true)]
    private IPaymentGateway Payments { get; set; } = null!; // the instance that the endpoints use

    [Fact]
    public async Task OrderIsAccepted()
    {
        var response = await _fixture.CreateClient().PostAsync("/orders/1", null, TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();
    }
}
```

What the application logs while it handles a request is in the output of the test that sent it.

The package brings the main package along, and needs exactly the same version of it. If your project also references the
main package, update both together.

The [documentation](https://github.com/Umplify/xunit-dependency-injection#testing-an-aspnet-core-application) describes
the order in which things start and stop, the configuration, the ways to refer to `Program`, and the limits.
