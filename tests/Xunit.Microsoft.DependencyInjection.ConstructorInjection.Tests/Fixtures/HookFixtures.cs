namespace Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests.Fixtures;

/// <summary>Records when xUnit.net tells a fixture that a test has finished. Has nothing to do with this library.</summary>
public abstract class RecordsFinishedTests(string name) : INotifyTestLifecycleAsync
{
    public ValueTask OnTestStartingAsync(IXunitTest test) => default;

    public ValueTask OnTestFinishedAsync(IXunitTest test)
    {
        InnerTestRun.Current.Record($"{name} fixture told that the test finished");
        return default;
    }
}

public class ClassHook() : RecordsFinishedTests("class");

public class CollectionHook() : RecordsFinishedTests("collection");

[CollectionDefinition(Name)]
public class CollectionWithAHook : ICollectionFixture<CollectionHook>
{
    public const string Name = "Collection fixture with a hook";
}

/// <summary>Replaces the notification that <see cref="TestBedFixture"/> relies on.</summary>
public class GenericHookFixture<T> : ScopeOffHookFixture;

[CollectionDefinition(Name)]
public class CollectionWithAGenericHookFixture<T> : ICollectionFixture<GenericHookFixture<T>>
{
    public const string Name = "Generic collection fixture with a hook";
}

/// <summary>Uses a scoped service from the beginning to the end of each test, as for a transaction.</summary>
public class UsesAServiceInItsHookFixture : RecordingFixture, INotifyTestLifecycleAsync
{
    private RecordedService? _service;

    public ValueTask OnTestStartingAsync(IXunitTest test)
    {
        _service = GetScopedService<RecordedService>(TestContext.Current.TestOutputHelper!);
        return default;
    }

    public ValueTask OnTestFinishedAsync(IXunitTest test)
    {
        _service!.Use("hook");
        return default;
    }
}
