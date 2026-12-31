namespace Xunit.Microsoft.DependencyInjection.Tests;

public class KeyedServiceResolutionTests(ITestOutputHelper testOutputHelper, ServicesFixture fixture)
    : TestBedWithDI<ServicesFixture>(testOutputHelper, fixture)
{
    [Theory]
    [InlineData("first", typeof(Greeter))]
    [InlineData("other", typeof(OtherGreeter))]
    public void RegisteredKey_ResolvesItsImplementation(string key, Type expected)
    {
        Assert.IsType(expected, _fixture.GetKeyedService<IGreeter>(key));
        Assert.IsType(expected, _fixture.GetKeyedService<IGreeter>(key, _testOutputHelper));
        Assert.IsType(expected, GetKeyedService<IGreeter>(key));
    }

    [Fact]
    public void UnknownKey_ReturnsNull()
    {
        Assert.Null(_fixture.GetKeyedService<IGreeter>("missing"));
        Assert.Null(_fixture.GetKeyedService<IGreeter>("missing", _testOutputHelper));
        Assert.Null(GetKeyedService<IGreeter>("missing"));
    }

    [Fact]
    public void UnregisteredServiceType_ReturnsNull()
        => Assert.Null(_fixture.GetKeyedService<UnregisteredService>("first"));

    [Fact]
    public void KeyedRegistration_IsNotResolvedWithoutItsKey()
    {
        Assert.NotNull(GetKeyedService<KeyedOnlyService>("key"));
        Assert.Null(_fixture.GetService<KeyedOnlyService>());
    }
}
