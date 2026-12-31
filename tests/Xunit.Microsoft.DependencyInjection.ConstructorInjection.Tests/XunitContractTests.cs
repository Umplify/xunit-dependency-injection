using System.Collections.Concurrent;
using System.Reflection;

namespace Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests;

#pragma warning disable xUnit1000 // The classes that InnerTestRun runs must not be found by the real run.

/// <summary>
/// Constructor injection relies on extension points of xUnit.net that are not documented in detail. If one of these
/// tests fails after an update of xUnit.net, that contract has changed, and the library has to be adapted before the
/// update is safe.
/// </summary>
[Collection(ChangesTheActivator.Name)]
public class XunitContractTests
{
    [Fact]
    public async Task ParametersWithoutAValue_ArriveAsMissingOrAsTheirDefault()
    {
        object?[]? received = null;
        using var _ = ChangesTheActivator.To(inner => new SpyActivator(inner, (constructor, arguments) =>
        {
            if (constructor.ReflectedType == typeof(HasUnmatchedParameters))
            {
                received = arguments;
            }
        }));

        await InnerTestRun.RunAsync(typeof(HasUnmatchedParameters));

        Assert.NotNull(received);
        Assert.Equal(4, received.Length);
        Assert.Same(Missing.Value, received[0]);
        Assert.Null(received[1]);
        Assert.Equal(5, received[2]);
        Assert.Equal(Array.Empty<string>(), received[3]);
    }

    internal class HasUnmatchedParameters(IUnregistered required, IGreeter? optional = null, int number = 5, params string[] rest)
    {
        [Fact]
        public void Test() => Assert.Fail($"Created with {required}, {optional}, {number}, {rest}.");
    }

    [Fact]
    public async Task WhileATestClassIsCreated_ItsTestAndFixturesAreAvailable()
    {
        var checks = 0;
        using var _ = ChangesTheActivator.To(inner => new SpyActivator(inner, (constructor, _) =>
        {
            if (constructor.ReflectedType != typeof(HasFixturesAtEveryLevel))
            {
                return;
            }
            var context = TestContext.Current;
            Assert.NotNull(context.Test);
            Assert.NotNull(context.TestOutputHelper);
            var testClass = Assert.IsType<IXunitTestClass>(context.TestClass, exactMatch: false);
            Assert.Equal(typeof(HasFixturesAtEveryLevel), testClass.Class);
            Assert.Equal([typeof(ClassFixtureOfTheCollection), typeof(SlowClassFixture)], testClass.ClassFixtureTypes.OrderBy(type => type.Name));
            Assert.Equal([typeof(CollectionLevelFixture)], testClass.TestCollection.CollectionFixtureTypes);
            Assert.Equal(
                [typeof(AssemblyLevelFixture), AssemblySwitch.FixtureType],
                testClass.TestCollection.TestAssembly.AssemblyFixtureTypes.OrderBy(type => type.Name));
            foreach (var type in new[] { typeof(SlowClassFixture), typeof(CollectionLevelFixture), typeof(AssemblyLevelFixture) })
            {
                var fixture = context.GetFixture(type);
                Assert.True(fixture.IsCompletedSuccessfully);
                Assert.IsType(type, fixture.Result);
            }
            Assert.True(((SlowClassFixture)context.GetFixture(typeof(SlowClassFixture)).Result!).IsInitialized);
            checks++;
        }));

        var run = await InnerTestRun.RunAsync(typeof(HasFixturesAtEveryLevel));

        run.AssertPassed();
        Assert.Equal(1, checks);
    }

    [Collection(CollectionWithBothKinds.Name)]
    internal class HasFixturesAtEveryLevel : IClassFixture<SlowClassFixture>
    {
        [Fact]
        public void Test() { }
    }

    public class SlowClassFixture : SupplierFixture
    {
        public bool IsInitialized { get; private set; }

        protected override async ValueTask InitializeAsyncCore()
        {
            await Task.Delay(20);
            IsInitialized = true;
        }
    }

    /// <summary>The attribute of this library is one of our own that implements the interface, not xUnit.net's.</summary>
    [Fact]
    public async Task FixtureOfOurAssemblyAttribute_IsCreatedBeforeTheTestClass()
    {
        ConcurrentQueue<Type> created = [];
        using var _ = ChangesTheActivator.To(
            inner => new SpyActivator(inner, (constructor, _) => created.Enqueue(constructor.ReflectedType!)));

        await InnerTestRun.RunAsync(typeof(HasFixturesAtEveryLevel));

        Type[] order = [.. created];
        Assert.Equal(typeof(HasFixturesAtEveryLevel), order[^1]);
        Assert.Contains(AssemblySwitch.FixtureType, order);
    }

    [Fact]
    public async Task FixturesAreToldThatATestFinished_AfterTheTestClassWasDisposed()
    {
        var run = await InnerTestRun.RunAsync(typeof(RecordsItsDisposal));

        run.AssertPassed();
        Assert.Equal(["test class disposed", "class fixture told that the test finished"], run.Events);
    }

    internal class RecordsItsDisposal : IClassFixture<ClassHook>, IAsyncDisposable
    {
        [Fact]
        public void Test() { }

        public async ValueTask DisposeAsync()
        {
            await Task.Yield();
            InnerTestRun.Current.Record("test class disposed");
        }
    }

    [Fact]
    public async Task FixtureThatFailsWhenATestFinished_FailsTheTest()
    {
        var run = await InnerTestRun.RunAsync(typeof(HasAFailingHook));

        run.AssertFailedWith("The hook failed.");
    }

    internal class HasAFailingHook : IClassFixture<FailingHook>
    {
        [Fact]
        public void Test() { }
    }

    public class FailingHook : INotifyTestLifecycleAsync
    {
        public ValueTask OnTestStartingAsync(IXunitTest test) => default;

        public ValueTask OnTestFinishedAsync(IXunitTest test) => throw new InvalidOperationException("The hook failed.");
    }
}
