using Xunit.Sdk;
using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Tests;

#pragma warning disable xUnit1000 // The classes that InnerTestRun runs must not be found by the real run.
#pragma warning disable xUnit1041 // Without the attribute, xUnit.net's own analyzer reports a service parameter, as it should.

/// <summary>
/// This assembly does not have the attribute that turns constructor injection on, so nothing may be different from a
/// version of the library without that feature.
/// </summary>
public class WithoutConstructorInjectionTests
{
    [Fact]
    public void ActivatorOfXunit_IsNotReplaced()
        => Assert.Equal(typeof(TypeActivator).Assembly, TypeActivator.Current.GetType().Assembly);

    [Theory]
    [InlineData(typeof(PlainClass))]
    [InlineData(typeof(DerivesFromTestBed))]
    public async Task ServiceParameter_IsReportedAsMissingByXunit(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        Assert.Equal(
            ["The following constructor parameters did not have matching fixture data: RecordedService service"],
            run.FailureMessages);
        Assert.Equal(["fixture disposed"], run.Events);
    }

    internal class PlainClass(RecordedService service) : IClassFixture<ScopeOffFixture>
    {
        [Fact]
        public void Test() => service.Use("test");
    }

    internal class DerivesFromTestBed(ScopeOnFixture fixture, RecordedService service) : TestBedWithDI<ScopeOnFixture>(fixture)
    {
        [Fact]
        public void Test() => service.Use("test");
    }

    [Fact]
    public async Task OptionalServiceParameter_KeepsItsDefault()
    {
        var run = await InnerTestRun.RunAsync(typeof(HasAnOptionalParameter));

        Assert.IsType<ITestPassed>(Assert.Single(run.Results), exactMatch: false);
    }

    internal class HasAnOptionalParameter(ScopeOffFixture fixture, RecordedService? service = null) : TestBedWithDI<ScopeOffFixture>(fixture)
    {
        [Inject] private RecordedService? Property { get; set; }

        [Fact]
        public void Test()
        {
            Assert.Null(service);
            Assert.Same(_fixture.GetService<RecordedService>(), Property);
        }
    }

    /// <summary>For example to test a helper of the class on its own.</summary>
    [Fact]
    public void TestBedWithoutInjectProperties_CanBeCreatedWithoutAFixture()
        => Assert.NotNull(new HasNoInjectProperties(TestContext.Current.TestOutputHelper!, null!));

    private class HasNoInjectProperties(ITestOutputHelper output, ScopeOffFixture fixture)
        : TestBedWithDI<ScopeOffFixture>(output, fixture);
}
