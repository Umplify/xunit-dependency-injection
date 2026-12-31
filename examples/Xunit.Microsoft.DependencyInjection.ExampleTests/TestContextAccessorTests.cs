namespace Xunit.Microsoft.DependencyInjection.ExampleTests;

/// <summary>
/// A singleton that takes <see cref="ITestContextAccessor"/> writes to the output of whichever test is calling it.
/// </summary>
public class TestContextAccessorTests(ITestOutputHelper testOutputHelper, TestContextAccessorFixture fixture)
    : TestBed<TestContextAccessorFixture>(testOutputHelper, fixture)
{
    [Fact]
    public void FirstTestSeesItsOwnLine() => AssertServiceWritesToCurrentTest("order-1");

    [Fact]
    public void SecondTestSeesItsOwnLine() => AssertServiceWritesToCurrentTest("order-2");

    private void AssertServiceWritesToCurrentTest(string orderId)
    {
        _fixture.GetService<OutputWritingGateway>(_testOutputHelper)!.Charge(orderId);

        Assert.Contains($"charging {orderId}", _testOutputHelper.Output);
    }
}
