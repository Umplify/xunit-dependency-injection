namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

public interface IGreeter
{
    string Greet(string name);
}

public class Greeter : IGreeter
{
    public string Greet(string name) => $"Hello, {name}!";
}

/// <summary>The smallest fixture: it registers the services that the tests need.</summary>
public class GreeterFixture : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton<IGreeter, Greeter>();
}

/// <summary>The smallest test class: it names its fixture and declares what it needs with <c>[Inject]</c>.</summary>
public class QuickStartTests(GreeterFixture fixture) : TestBedWithDI<GreeterFixture>(fixture)
{
    [Inject]
    private IGreeter Greeter { get; set; } = null!;

    [Fact]
    public void GreetsByName() => Assert.Equal("Hello, Ada!", Greeter.Greet("Ada"));
}

/// <summary>The same with constructor injection, which <c>ConstructorInjectionSetup.cs</c> turns on. It needs no base class.</summary>
public class QuickStartConstructorTests(IGreeter greeter) : IClassFixture<GreeterFixture>
{
    [Fact]
    public void GreetsByName() => Assert.Equal("Hello, Ada!", greeter.Greet("Ada"));
}
