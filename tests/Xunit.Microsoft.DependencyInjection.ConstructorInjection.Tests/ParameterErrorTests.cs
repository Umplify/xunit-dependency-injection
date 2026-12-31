namespace Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests;

#pragma warning disable xUnit1000 // The classes that InnerTestRun runs must not be found by the real run.
#pragma warning disable xUnit1041 // Reported for the undeclared fixtures, as it should be. Not for services: our analyzer hides those.

/// <summary>Checks how a test fails if a constructor parameter has no value. No case is skipped silently.</summary>
public class ParameterErrorTests
{
    [Fact]
    public async Task UnregisteredServices_AreAllReported()
    {
        var run = await InnerTestRun.RunAsync(typeof(NeedsUnregisteredServices));

        run.AssertFailedWith(
            "The following constructor parameters did not have matching fixture data: IUnregistered one, IGreeter two, Version three. " +
            "AssemblyLevelFixture, which supplies NeedsUnregisteredServices, does not register: " +
            "IUnregistered one, IGreeter two (key \"unknown\"), Version three.");
    }

    internal class NeedsUnregisteredServices(
        Supplier registered, IUnregistered one, [FromKeyedServices("unknown")] IGreeter two, Version three)
    {
        [Fact]
        public void Test() => Assert.Fail($"Created with {registered}, {one}, {two}, {three}.");
    }

    /// <summary>As in Microsoft's container.</summary>
    [Fact]
    public async Task NullableParameterWithoutADefault_IsRequired()
    {
        var run = await InnerTestRun.RunAsync(typeof(NeedsANullableService));

        run.AssertFailedWith(
            "The following constructor parameters did not have matching fixture data: IUnregistered service. " +
            "AssemblyLevelFixture, which supplies NeedsANullableService, does not register: IUnregistered service.");
    }

    internal class NeedsANullableService(IUnregistered? service)
    {
        [Fact]
        public void Test() => Assert.Fail($"Created with {service}.");
    }

    [Theory]
    [InlineData(typeof(NeedsABrokenService))]
    [InlineData(typeof(AcceptsABrokenService))]
    public async Task ServiceThatCannotBeCreated_ErrorHasTheReasonAndTheOriginalException(Type testClass)
    {
        var run = await InnerTestRun.RunAsync(testClass);

        var failure = Assert.IsType<ITestFailed>(Assert.Single(run.Results), exactMatch: false);
        Assert.Equal([typeof(InvalidOperationException).FullName, typeof(InvalidOperationException).FullName], failure.ExceptionTypes);
        Assert.StartsWith(
            $"Cannot inject the constructor parameter ServiceWithMissingDependency broken of {testClass.Name}: " +
            "resolving it from AssemblyLevelFixture failed. Unable to resolve service for type",
            failure.Messages[0]);
        Assert.EndsWith(failure.Messages[1], failure.Messages[0]);
    }

    internal class NeedsABrokenService(ServiceWithMissingDependency broken)
    {
        [Fact]
        public void Test() => Assert.Fail($"Created with {broken}.");
    }

    /// <summary>An optional parameter does not hide that a registration is broken.</summary>
    internal class AcceptsABrokenService(ServiceWithMissingDependency? broken = null)
    {
        [Fact]
        public void Test() => Assert.Fail($"Created with {broken}.");
    }

    [Fact]
    public async Task RegistrationThatReturnsNull_ErrorSaysSo()
    {
        var run = await InnerTestRun.RunAsync(typeof(NeedsAServiceThatIsNull));

        run.AssertFailedWith(
            "Cannot inject the constructor parameter IAlwaysNull service of NeedsAServiceThatIsNull: " +
            "its registration in AssemblyLevelFixture returned null.");
    }

    internal class NeedsAServiceThatIsNull(IAlwaysNull service)
    {
        [Fact]
        public void Test() => Assert.Fail($"Created with {service}.");
    }

    [Fact]
    public async Task RegistrationThatReturnsNull_OptionalParameterKeepsItsDefault()
    {
        var run = await InnerTestRun.RunAsync(typeof(AcceptsAServiceThatIsNull));

        run.AssertPassed();
    }

    internal class AcceptsAServiceThatIsNull(IAlwaysNull? service = null)
    {
        [Fact]
        public void Test() => Assert.Null(service);
    }

    [Fact]
    public async Task UndeclaredFixture_ErrorSaysToDeclareIt()
    {
        var run = await InnerTestRun.RunAsync(typeof(TakesAnUndeclaredFixture));

        run.AssertFailedWith(
            "The following constructor parameters did not have matching fixture data: UndeclaredFixture fixture. " +
            "UndeclaredFixture is not declared as a fixture of TakesAnUndeclaredFixture. Let the class implement " +
            "IClassFixture<UndeclaredFixture>, or declare exactly that type as a collection or assembly fixture.");
    }

    internal class TakesAnUndeclaredFixture(UndeclaredFixture fixture)
    {
        [Fact]
        public void Test() => Assert.Fail($"Created with {fixture}.");
    }

    [Fact]
    public async Task UndeclaredFixtureAndUnregisteredService_BothAreExplained()
    {
        var run = await InnerTestRun.RunAsync(typeof(TakesAnUndeclaredFixtureAndAnUnregisteredService));

        run.AssertFailedWith(
            "The following constructor parameters did not have matching fixture data: UndeclaredFixture fixture, IUnregistered service. " +
            "UndeclaredFixture is not declared as a fixture of TakesAnUndeclaredFixtureAndAnUnregisteredService. Let the class implement " +
            "IClassFixture<UndeclaredFixture>, or declare exactly that type as a collection or assembly fixture. " +
            "AssemblyLevelFixture, which supplies TakesAnUndeclaredFixtureAndAnUnregisteredService, does not register: IUnregistered service.");
    }

    internal class TakesAnUndeclaredFixtureAndAnUnregisteredService(UndeclaredFixture fixture, IUnregistered service)
    {
        [Fact]
        public void Test() => Assert.Fail($"Created with {fixture}, {service}.");
    }

    [Fact]
    public async Task NoFixture_ErrorSaysThatOneIsNeeded()
    {
        var run = await InnerTestRun.RunAsync(typeof(NeedsAService), assemblyFixtures: [AssemblySwitch.FixtureType]);

        run.AssertFailedWith(
            "The following constructor parameters did not have matching fixture data: IGreeter service. " +
            "NeedsAService has no fixture derived from TestBedFixture that could supply services.");
    }

    internal class NeedsAService(IGreeter service)
    {
        [Fact]
        public void Test() => Assert.NotNull(service);
    }

    /// <summary>Declaring the fixture would also supply the service, so the error is only about the fixture.</summary>
    [Fact]
    public async Task NoFixtureBecauseItIsUndeclared_ErrorSaysToDeclareIt()
    {
        var run = await InnerTestRun.RunAsync(
            typeof(TakesAnUndeclaredFixtureAndAService), assemblyFixtures: [AssemblySwitch.FixtureType]);

        run.AssertFailedWith(
            "The following constructor parameters did not have matching fixture data: UndeclaredFixture fixture, IGreeter service. " +
            "UndeclaredFixture is not declared as a fixture of TakesAnUndeclaredFixtureAndAService. Let the class implement " +
            "IClassFixture<UndeclaredFixture>, or declare exactly that type as a collection or assembly fixture.");
    }

    internal class TakesAnUndeclaredFixtureAndAService(UndeclaredFixture fixture, IGreeter service)
    {
        [Fact]
        public void Test() => Assert.Fail($"Created with {fixture}, {service}.");
    }

    /// <summary>xUnit.net creates fixtures in the same way as test classes, but they are not injected into.</summary>
    [Fact]
    public async Task FixtureWithAServiceParameter_IsLeftToXunit()
    {
        var run = await InnerTestRun.RunAsync(typeof(HasAFixtureThatNeedsAService));

        run.AssertFailedWith(
            "Class fixture type 'Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests.ParameterErrorTests+FixtureThatNeedsAService' " +
            "had one or more unresolved constructor arguments: IGreeter service");
    }

    internal class FixtureThatNeedsAService(IGreeter service)
    {
        public IGreeter Service { get; } = service;
    }

    internal class HasAFixtureThatNeedsAService(IGreeter service) : IClassFixture<FixtureThatNeedsAService>
    {
        [Fact]
        public void Test() => Assert.NotNull(service);
    }

    /// <summary>xUnit.net creates such a fixture when it is first asked for, which can be in the middle of a test.</summary>
    [Fact]
    public async Task GenericFixtureCreatedByATest_IsLeftToXunit()
    {
        var run = await InnerTestRun.RunAsync(typeof(AsksForAGenericFixture));

        run.AssertPassed();
    }

    [Collection(CollectionWithAGenericFixtureThatNeedsAService<object>.Name)]
    internal class AsksForAGenericFixture
    {
        [Fact]
        public async Task Test()
        {
            var exception = await Assert.ThrowsAsync<TestPipelineException>(
                async () => await TestContext.Current.GetFixture<GenericFixtureThatNeedsAService<string>>());

            Assert.EndsWith("had one or more unresolved constructor arguments: IGreeter service", exception.Message);
        }
    }
}
