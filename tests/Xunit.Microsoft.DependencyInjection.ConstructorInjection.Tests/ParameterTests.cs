using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests;

/// <summary>
/// Every kind of constructor parameter that gets a value: xUnit.net runs this class like any other, with the
/// assembly's fixture as the only one.
/// </summary>
public class ParameterTests(
    Supplier service,
    IEnumerable<IGreeter> services,
    IEnumerable<IUnregistered> noServices,
    ILogger<ParameterTests> logger,
    IServiceProvider serviceProvider,
    IServiceScopeFactory scopeFactory,
    [FromKeyedServices("first")] IGreeter keyed,
    [FromKeyedServices(2)] IGreeter keyedByNumber,
    [FromKeyedServices(null)] IGreeter withNullKey,
    [FromKeyedServices] IGreeter withInheritedKey,
    [FromKeyedService("first")] IGreeter keyedByOurAttribute,
    ITestOutputHelper output,
    ITestContextAccessor contextAccessor,
    AssemblyLevelFixture fixture,
    [Optional] IGreeter? optionalWithoutDefault,
    IGreeter? optional = null,
    [FromKeyedServices(2)] IGreeter? optionalKeyed = null,
    IUnregistered? optionalUnregistered = null,
    [FromKeyedServices("unknown")] IGreeter? optionalUnknownKey = null,
    int number = 5,
    string text = "default",
    CancellationToken token = default,
    params string[] rest)
{
    [Fact]
    public void RegisteredService_IsInjected()
    {
        Assert.Equal(typeof(AssemblyLevelFixture), service.Fixture);
        Assert.IsType<Greeter>(Assert.Single(services));
        // As in any class that the container creates.
        Assert.Empty(noServices);
    }

    [Fact]
    public void Logger_WritesToTheTestOutput()
    {
        logger.LogInformation("written by an injected logger");

        Assert.Contains("written by an injected logger", output.Output);
    }

    [Fact]
    public void ServiceProvider_IsTheScopeOfTheTest()
    {
        Assert.NotSame(fixture.GetServiceProvider(), serviceProvider);
        Assert.Same(service, serviceProvider.GetService<Supplier>());
        using var scope = scopeFactory.CreateScope();
        Assert.NotSame(serviceProvider, scope.ServiceProvider);
    }

    [Fact]
    public void KeyedService_IsInjectedByKey()
    {
        Assert.IsType<FirstGreeter>(keyed);
        Assert.IsType<SecondGreeter>(keyedByNumber);
        Assert.IsType<FirstGreeter>(keyedByOurAttribute);
    }

    /// <summary>As in Microsoft's container: a test class has no key of its own that a parameter could inherit.</summary>
    [Fact]
    public void AttributeWithoutAKey_InjectsTheServiceWithoutAKey()
    {
        Assert.IsType<Greeter>(withNullKey);
        Assert.IsType<Greeter>(withInheritedKey);
    }

    [Fact]
    public async Task ValuesOfXunit_AreKept()
    {
        Assert.Same(TestContext.Current.TestOutputHelper, output);
        Assert.Same(TestContext.Current, contextAccessor.Current);
        Assert.Same(await TestContext.Current.GetFixture<AssemblyLevelFixture>(), fixture);
        Assert.Empty(rest);
    }

    [Fact]
    public void RegisteredOptionalService_IsInjected()
    {
        Assert.IsType<Greeter>(optional);
        Assert.IsType<SecondGreeter>(optionalKeyed);
        Assert.IsType<Greeter>(optionalWithoutDefault);
    }

    [Fact]
    public void UnregisteredOptionalParameter_KeepsItsDefault()
    {
        Assert.Null(optionalUnregistered);
        Assert.Null(optionalUnknownKey);
        Assert.Equal(5, number);
        Assert.Equal("default", text);
        Assert.False(token.CanBeCanceled);
    }
}
