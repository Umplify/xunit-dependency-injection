namespace Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests;

#pragma warning disable xUnit1000 // The classes that InnerTestRun runs must not be found by the real run.

/// <summary>Checks constructor injection together with other extensions that create test classes.</summary>
[Collection(ChangesTheActivator.Name)]
public class OtherActivatorTests
{
    [Fact]
    public async Task ActivatorInstalledBefore_IsStillUsed()
    {
        var run = await InnerTestRun.RunAsync(typeof(NeedsBoth));

        run.AssertPassed();
        Assert.Equal([OtherExtensionActivator.InstalledEarlier], run.Events);
    }

    [Fact]
    public async Task ActivatorInstalledAfterwards_CanWrapOurs()
    {
        using var _ = ChangesTheActivator.To(ours => new OtherExtensionActivator(ours, "installed later"));

        var run = await InnerTestRun.RunAsync(typeof(NeedsBoth));

        run.AssertPassed();
        Assert.Equal(["installed later"], run.Events);
    }

    internal class NeedsBoth(Supplier ours, SuppliedByAnotherExtension theirs)
    {
        [Fact]
        public void Test()
        {
            Assert.Equal(typeof(AssemblyLevelFixture), ours.Fixture);
            InnerTestRun.Current.Record(theirs.Name);
        }
    }

    /// <summary>The documented way to lose the feature: the test fails as it does without constructor injection.</summary>
    [Fact]
    public async Task ActivatorThatDoesNotChain_TurnsConstructorInjectionOff()
    {
        using var _ = ChangesTheActivator.To(_ => new ActivatorThatDoesNotChain());

        var run = await InnerTestRun.RunAsync(typeof(NeedsOurs));

        run.AssertFailedWith("The following constructor parameters did not have matching fixture data: Supplier supplier");
    }

    internal class NeedsOurs(Supplier supplier)
    {
        [Fact]
        public void Test() => Assert.NotNull(supplier);
    }

    /// <summary>The activator serves the whole process, but the attribute turns the feature on for one assembly.</summary>
    [Fact]
    public async Task AssemblyWithoutTheAttribute_InTheSameProcess_IsLeftAlone()
    {
        var required = await InnerTestRun.RunAsync(typeof(NeedsOurs), assemblyFixtures: [typeof(AssemblyLevelFixture)]);
        var optional = await InnerTestRun.RunAsync(typeof(KeepsTheDefault), assemblyFixtures: [typeof(AssemblyLevelFixture)]);

        required.AssertFailedWith("The following constructor parameters did not have matching fixture data: Supplier supplier");
        optional.AssertPassed();
    }

    internal class KeepsTheDefault(Supplier? supplier = null)
    {
        [Fact]
        public void Test() => Assert.Null(supplier);
    }

    [Fact]
    public async Task SecondRunInTheSameProcess_DoesNotInstallOursAgain()
    {
        var installed = TypeActivator.Current;
        Assert.IsNotType<OtherExtensionActivator>(installed);

        var run = await InnerTestRun.RunAsync(typeof(NeedsOurs));

        run.AssertPassed();
        Assert.Same(installed, TypeActivator.Current);
    }
}
