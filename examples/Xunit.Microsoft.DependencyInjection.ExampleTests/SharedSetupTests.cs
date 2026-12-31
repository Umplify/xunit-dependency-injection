namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>Stands in for something that takes long to start, such as a database in a container.</summary>
public class DatabaseServer
{
    public string ConnectionString { get; } = $"Server={Guid.NewGuid():N}";
}

[CollectionDefinition(Name)]
public class DatabaseCollection : ICollectionFixture<DatabaseServer>
{
    public const string Name = "Database";
}

/// <summary>Each test class has a container of its own, but all of them use the server of the collection.</summary>
public class DatabaseFixture(DatabaseServer server) : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton(server);
}

/// <summary>
/// Example showing how test classes share what is expensive to set up: it is a collection fixture, and the fixture that
/// registers the services takes it in its constructor.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class OrderTableTests(DatabaseFixture fixture, DatabaseServer server) : TestBedWithDI<DatabaseFixture>(fixture)
{
    [Inject]
    private DatabaseServer Injected { get; set; } = null!;

    [Fact]
    public void TheServerIsTheOneOfTheCollection() => Assert.Same(server, Injected);
}

[Collection(DatabaseCollection.Name)]
public class CustomerTableTests(DatabaseFixture fixture, DatabaseServer server) : TestBedWithDI<DatabaseFixture>(fixture)
{
    [Inject]
    private DatabaseServer Injected { get; set; } = null!;

    [Fact]
    public void TheServerIsTheOneOfTheCollection() => Assert.Same(server, Injected);
}
