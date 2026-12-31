# Running your tests on xUnit.net v4

From version 10.1.0 on, this library needs **xunit.v3 4.x**. Most test code carries over from 3.x unchanged. What changes is
how tests are run, and how they can run in parallel.

## Microsoft Testing Platform is now required

xunit.v3 4.x runs on **Microsoft Testing Platform (MTP) v2**, and the .NET 10 SDK and later no longer bridge MTP
test projects through VSTest. Without any change, `dotnet test` fails during the build:

```text
error : Testing with VSTest target is no longer supported by Microsoft.Testing.Platform on .NET 10 SDK
and later. If you use dotnet test, you should opt-in to the new dotnet test experience.
```

Opt in once, per repository, by adding a `test` section to `global.json` next to your solution:

```json
{
  "test": {
    "runner": "Microsoft.Testing.Platform"
  }
}
```

That is the only change most projects need. Two follow-ups apply if you script `dotnet test` in CI, because
Microsoft Testing Platform rejects switches that only VSTest has:

| VSTest (xUnit.net v3 3.x)                  | Microsoft Testing Platform (xUnit.net v4)                             |
| ------------------------------------------ | --------------------------------------------------------------------- |
| `--logger trx`                              | `--report-trx` (reference `Microsoft.Testing.Extensions.TrxReport`)     |
| `--collect "XPlat Code Coverage"` (coverlet) | `--coverage` (reference `Microsoft.Testing.Extensions.CodeCoverage`)    |
| `dotnet test MyTests.csproj`                | `dotnet test --project MyTests.csproj`                                  |

The examples project in this repository shows the resulting package set, and `azure-pipelines.yml` shows the
matching CI configuration.

## Full test parallelization

Version 4 can run **every** test in an assembly concurrently, instead of only
parallelizing across test collections.

| `ParallelMode` | Behaviour                                                                       |
| -------------- | ------------------------------------------------------------------------------- |
| `None`         | Every test runs sequentially.                                                     |
| `Collections`  | Tests in different collections run concurrently; tests inside one do not. **Default.** |
| `All`          | Every test runs concurrently, regardless of collection or shared fixture.         |

The default is unchanged, so upgrading does not alter how your tests are scheduled. To opt in, either set it
in `testconfig.json` at the root of your test project:

```json
{
  "xUnit": {
    "parallelMode": "all"
  }
}
```

Or declare it in code:

```csharp
using Xunit.Sdk;
using Xunit.v3;

[assembly: Parallelization(Mode = ParallelMode.All)]
```

### What this library guarantees under `ParallelMode.All`

`TestBedFixture` builds its container lazily on first use. As of 10.1.0 that initialization is **thread-safe**:
however many tests reach the fixture at once, exactly one `ServiceProvider` is built and every caller gets the
same instance. See `ParallelFixtureAccessTests` in the
[unit test project](https://github.com/Umplify/xunit-dependency-injection/tree/main/tests/Xunit.Microsoft.DependencyInjection.Tests) for the regression tests covering it.

### What still needs your attention

A singleton is shared by every test that shares the fixture. Under `Collections` those tests run one at a time and
never observe each other. Under `All` they run simultaneously, and any singleton with mutable state,
such as counters, caches or collected output, mixes what the tests do.

If you want per-test state, register the service as scoped. Because [each test has its own scope](README.md#a-scope-for-each-test),
`[Inject]` and `GetService<T>()` then provide instances that no other test sees. If the fixture turns `UsePerTestScope`
off, tests share scoped services too.

You can also resolve a single service through a new scope, which hands out a fresh instance per call:

```csharp
var service = GetScopedService<IMyScopedService>();   // or _fixture.GetAsyncScope()
```

The instance stays usable until the calling test has finished and is then disposed. Tests running at the same
time never dispose each other's scoped services.

Otherwise, opt the affected scope out of parallelization. Once parallelization is disabled at one layer it
cannot be re-enabled below it:

```csharp
[CollectionDefinition("Not parallel", DisableParallelization = true)]          // whole collection
public class NotParallelCollection { }

[TestClass(DisableParallelization = true)]                                     // one class
public class NotParallelTests
{
    [Fact(DisableParallelization = true)]                                      // one test
    public void NotParallel() { }
}
```

`[Theory]` and theory data rows have `DisableParallelization` too.

## Fixtures can hook the test lifecycle

In v4 a fixture can observe the assembly, collection, class, method and test lifecycle directly, for example for setup
and cleanup around a test class:

```csharp
using Xunit.v3;

public class LifecycleAwareFixture : TestBedFixture, INotifyTestClassLifecycleAsync
{
    private readonly List<string> _startedClasses = [];
    private readonly List<string> _finishedClasses = [];

    public IReadOnlyList<string> StartedClasses => _startedClasses;

    public IReadOnlyList<string> FinishedClasses => _finishedClasses;

    public ValueTask OnTestClassStartingAsync(IXunitTestClass testClass)
    {
        _startedClasses.Add(testClass.TestClassSimpleName);
        return default;
    }

    public ValueTask OnTestClassFinishedAsync(IXunitTestClass testClass)
    {
        _finishedClasses.Add(testClass.TestClassSimpleName);
        return default;
    }

    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services
            .AddSingleton<ICalculator, Calculator>()
            .Configure<Options>(config => configuration.GetSection("Options").Bind(config));
}
```

Synchronous counterparts (`INotifyTestClassLifecycle`) and equivalents for the other levels
(`INotifyTestAssemblyLifecycle`, `INotifyTestCollectionLifecycle`, `INotifyTestMethodLifecycle`,
`INotifyTestLifecycle`, `INotifyTestCaseLifecycle`, plus `...Async` variants) are available too. This
fixture is `Fixtures/LifecycleAwareFixture.cs` in the examples project, and `LifecycleNotificationTests.cs` uses it.

To observe individual tests, prefer `INotifyTestLifecycle`. `TestBedFixture` uses `INotifyTestLifecycleAsync` itself
to dispose the scopes behind `GetScopedService<T>()` and `UsePerTestScope`; a fixture that implements it again replaces
that. From 11.1 the scopes are then disposed as the last step of `TestBed<TFixture>.DisposeAsync()`: still after each
test, but before the fixture's own `OnTestFinishedAsync` runs. If that step does not run, because the test class does not
derive from `TestBed<TFixture>`, replaces `DisposeAsync` without calling it, or throws in its constructor or
`InitializeAsync`, they are disposed after the test case (from 12.0; before, with the fixture). `TestBedFixture` uses
`INotifyTestCaseLifecycleAsync` for that, so prefer `INotifyTestCaseLifecycle` as well. In a project that turns
[constructor injection](README.md#constructor-injection-into-test-classes-preview) on, the scope behind injected constructor
parameters is always disposed before `OnTestFinishedAsync`.

From 11.2 the same goes for test methods: prefer `INotifyTestMethodLifecycle`, because `TestBedFixture` uses
`INotifyTestMethodLifecycleAsync` to dispose the services behind [`[ServiceData]`](README.md#theory-data-from-services). If a
fixture implements that again, those services last until the fixture is disposed.

## Other v4 additions worth knowing

* **Test class and method orderers.** `ITestClassOrderer` and `ITestMethodOrderer` join the existing collection
  and case orderers. Ordering is applied collection → class → method → case.
* **Generic attributes.** `[TestCaseOrderer<TOrderer>]`, `[TestClassOrderer<TOrderer>]` and friends replace the
  `typeof(...)` form with a compile-time checked one.
* **Assertion improvements.** `Assert.All` / `Assert.AllAsync` take a `throwIfEmpty` argument so an empty
  collection can be treated as a failure, and `Assert.OverrideMaxStringLength`,
  `Assert.OverrideMaxEnumerableLength`, `Assert.OverrideMaxObjectDepth` and
  `Assert.OverrideMaxObjectMemberCount` let a single test widen the truncation limits in failure messages.
* **`removeAsyncSuffix`.** A `methodDisplayOptions` value that strips the `Async` suffix from test names.
* **Native AOT.** Test projects can now be published ahead-of-time compiled.
* **Retired platforms.** MTP v1 and Mono are no longer supported by xUnit.net.

Full details are in the [xUnit.net v3 4.0.0 release notes](https://xunit.net/releases/v3/4.0.0).
