# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [12.0.0] - 2026-12-31

Major release: the opt-in behavior of 11.x is now the default, and the oldest APIs are deprecated. No API was removed, so
existing code still compiles, unless it treats warnings as errors. Tests that relied on the old defaults can fail; see
*Migration Guide*.

### Breaking Changes
- **`[Inject]` is required by default.** If the service cannot be resolved, creating the test class fails, with a message
  that names the property, the service and the fixture. The property used to stay `null`. To get that back, use
  `[Inject(Required = false)]`. (#370)
- **Each test has its own service scope by default.** `[Inject]` properties and the `GetService<T>()`,
  `GetKeyedService<T>()` and `ResolveService()` helpers of `TestBedWithDI` resolve from it. Scoped services no longer
  keep their state from one test of a class to the next, and they and disposable transient services are disposed after
  each test. To get the old behavior back, override `UsePerTestScope` and return `false`. That also turns the validation
  of scopes off, unless you override `GetServiceProviderOptions()`. (#370)
- **The container validates scopes by default.** Methods that use the root container, such as `_fixture.GetService<T>()`,
  throw for scoped services, and so does every singleton that depends on one. Use `_fixture.GetScopedService<T>()` or
  `GetAsyncScope()`. To turn this off, override `GetServiceProviderOptions()` and return
  `new() { ValidateScopes = false }`. In a `TestBedHostFixture` or a `TestBedWebApplicationFixture`, the host or the
  application still decides. (#370)
- **User secrets override JSON files by default**, as in an application. Environment variables still override both. To
  get the old order back, override `UseStandardConfigurationPrecedence` and return `false`. (#370)
- `TestBedFactoryFixture.CreateTestInstance` throws if a constructor parameter needs a scoped service while the container
  validates scopes. It used to try another constructor or use the default of the parameter. Pass the service as an
  additional parameter. (#370)
- `base.GetServiceProviderOptions()` no longer returns `null` in a `TestBedFixture`, so an override such as
  `base.GetServiceProviderOptions() ?? new() { ValidateOnBuild = true }` has no effect any more. (#370)

### Deprecated
- The methods of `TestBedFixture` that take an `ITestOutputHelper`: `GetServiceProvider`, `GetService<T>`,
  `GetKeyedService<T>`, `GetScopedService<T>` and `GetAsyncScope`. Leave the output helper out. Logs go to the output of
  the running test without it. (#371)
- `TestBedFactoryFixture`. Derive the fixture from `TestBedFixture`, and create objects with
  `ActivatorUtilities.CreateInstance<T>(scope.ServiceProvider, ...)` and a scope from `GetAsyncScope()`. Replace
  `[FromKeyedService]` with `[FromKeyedServices]` first, because `ActivatorUtilities` ignores it. `MIGRATION.md` lists
  all differences. (#371)

These APIs still work as before and are planned to be removed in 13.0. Using them reports the warning `XUDI0001`, which
fails the build if you treat warnings as errors. To silence only this warning, add `XUDI0001` to `NoWarn`.

### Changed
- `UsePerTestScope` is no longer a preview. (#370)
- When the container refuses a service because of its scope, the exception now also says what to do. `ResolveService()`
  and `[Inject(Required = false)]` still return `null` and write this to the test output. (#370)
- If a fixture implements `INotifyTestLifecycleAsync` itself, and the test class does not release its scopes, they are now
  disposed after the test case, not with the fixture. For this, `TestBedFixture` implements
  `INotifyTestCaseLifecycleAsync`. In a fixture of your own, prefer `INotifyTestCaseLifecycle`. (#370)
- The documentation has a new structure. The README starts with a quick start and compares the library with
  Xunit.DependencyInjection. Reference material moved to `FIXTURES.md`, `HOST_FIXTURES.md` and `XUNIT_V4.md`.
  `MIGRATION.md` describes how to move from `_fixture.GetService<T>()` to injection, and how to upgrade to 12.0. (#372)

### Fixed
- The scopes of Xunit.StaFact tests lasted until the fixture was disposed, unless constructor injection was turned on.
  They are now disposed after the test case. (#370)

### Migration Guide
To migrate from version 11.x to 12.0.0:
1. Update the package reference to version 12.0.0, and `Xunit.Microsoft.DependencyInjection.AspNetCore` to the same
   version if you use it.
2. To fix tests later, first keep the old defaults: derive your fixtures from a base class that overrides
   `UsePerTestScope` and `UseStandardConfigurationPrecedence` and returns `false` from both.
3. Run the tests. For each failure, the exception names the service and says what to do.
4. Replace the APIs that the compiler reports as `XUDI0001`.

[`MIGRATION.md`](MIGRATION.md#to-120) has the symptoms, the fix and the opt-out for each new default, and
[the replacement for each deprecated API](MIGRATION.md#deprecated-apis).

## [11.2.0] - 2026-12-31

Minor release: fixtures for applications built on the generic host and on ASP.NET Core, and theory data from
services. No API was removed or changed. The package has one new dependency; see *Changed*.

### Added
- **A fixture for ASP.NET Core applications, in the new package `Xunit.Microsoft.DependencyInjection.AspNetCore`.**
  Derive from `TestBedWebApplicationFixture<TProgram>` to run an application in memory with
  `WebApplicationFactory<TProgram>`. Tests send requests with `CreateClient()`, and `[Inject]`, constructor injection
  and `[ServiceData]` use the container of the application. Replace its services by overriding `AddServices`, and
  configure it with `ConfigureWebHost` and `EnvironmentName`. Logs of a request go to the output of the test that sent
  it. The package needs exactly the same version of `Xunit.Microsoft.DependencyInjection`, so update both
  together. (#367)
- **A fixture for applications built on the generic host.** Derive from `TestBedHostFixture` instead of
  `TestBedFixture` to get an `IHost` with the defaults of `Host.CreateApplicationBuilder`: environments,
  `appsettings.{Environment}.json` and hosted services, which start before the first test and stop with the fixture.
  Configure it by overriding `ConfigureHost`, `AddServices` and `EnvironmentName`. It works with `[Inject]`,
  constructor injection and `[ServiceData]`. The environment is `Development` on every machine unless you override it,
  and each test gets its own service scope: `UsePerTestScope` is `true` by default in this fixture. (#366)
- **Theory data from services.** `[ServiceData(nameof(Method))]` reads the rows of a theory from a static method of the
  test class that takes services, resolved from the class's `TestBedFixture`. The method can be asynchronous, and its
  services stay alive until all tests of the theory have finished. The rows are read when the theory runs, so Test
  Explorer lists the theory as a single test until then. (#368)
- `TestBedFixture.GetScopedService<T>()` resolves a scoped service without an `ITestOutputHelper`, as the other fixture
  methods have done since 10.2. (#360)

### Changed
- The package now depends on Microsoft.Extensions.Hosting (10.0.16 on `net10.0`, 11.0.1 on `net11.0`). If your project
  references an older version of it directly, restore fails with NU1605 until you raise that reference. (#366)

## [11.1.0] - 2026-12-31

Minor release: .NET 10 support, constructor injection and per-test scopes as previews, and compile-time
diagnostics. No API was removed or changed. Some fixes change what existing tests do or print; see *Changed* and
*Fixed*.

### Added
- **.NET 10 support.** The package now targets both `net10.0` and `net11.0`, so .NET 10 projects can use this
  version and later. On `net10.0` it depends on the 10.0.x Microsoft.Extensions.* packages, on `net11.0` on
  11.0.x. (#379)
- **Preview: constructor injection into test classes.** Add `[assembly: EnableConstructorInjection]` to a test
  project, and its test classes can take services as constructor parameters, with or without a base class. The
  services come from the class, collection or assembly fixture derived from `TestBedFixture`, in a scope that
  belongs to the test. Keyed services and optional parameters are supported. The attribute is marked as
  experimental, so using it requires suppressing `XUDI0002`. This may change in any 11.x release. (#365)
- **Preview: a service scope for each test.** Override `UsePerTestScope` on a fixture and return `true`. `[Inject]`
  properties and the `GetService<T>()`, `GetKeyedService<T>()` and `ResolveService()` helpers of `TestBedWithDI`
  then resolve from a scope that belongs to the test and is disposed after it. The default is `false` in 11.x and
  is planned to become `true` in 12.0. This may change in any 11.x release. (#363)
- **Compile-time diagnostics.** The package now includes Roslyn analyzers, with no new dependencies. `XUDI1001`
  (warning) reports an `[Inject]` property that is never set because it has no setter. `XUDI1002` and `XUDI1003`
  (info) report other places where `[Inject]` is ignored. If you treat warnings as errors, `XUDI1001` can fail your
  build: add a setter, or see [DIAGNOSTICS.md](DIAGNOSTICS.md) for how to turn a rule off. `XUDISPR01` hides
  xUnit.net's `xUnit1041` warning on injected constructor parameters in projects that turn constructor injection
  on. (#364)
- Override `TestBedFixture.ConfigureOutputLogger` to set the built-in logger's minimum level, scopes, category, UTC
  timestamps or timestamp format through `OutputLoggerOptions`. (#362)
- `TestBedFixture` registers xUnit.net's `ITestContextAccessor`, so services can reach the running test, for example
  to write to its output. Your own registration takes precedence. (#361)

### Changed
- If a fixture implements `INotifyTestLifecycleAsync` itself, the scopes behind `GetScopedService<T>()` are now
  disposed after each test in classes derived from `TestBed<TFixture>`, not with the fixture. This happens before
  the fixture's own `OnTestFinishedAsync` runs. (#363)
- The test-output logger treats `LogLevel.None` as disabled: `IsEnabled` returns `false` and nothing is written. (#362)
- Updated the Microsoft.Extensions.* packages for `net11.0` from 11.0.0 to 11.0.1 (#379)
- The XML documentation file is no longer duplicated at the package root; it is in each `lib/` folder (#379)
- The pipelines run all test projects on both frameworks (#379)

### Fixed
- **`Clear()` and `Dispose(bool)` overrides of a test class never ran.** They now run once after each test, after
  `DisposeAsyncCore()`. Cleanup code that was skipped until now starts to run, so a test fails if that code throws.
  If you call `Clear()` yourself to work around this, remove the call. (#392)
- **`[Inject]` skipped properties declared on a base class** if they were `private` or had a `private set`, even
  with `Required = true`. They are now injected wherever in the class hierarchy they are declared. Properties
  that stayed `null` are now set, and an unresolvable `Required` one now throws as documented. (#385)
- **The test-output logger dropped exceptions.** `LogError(ex, "failed")` wrote only the message. The exception now
  follows it, with its stack trace and inner exceptions, so output of such calls gets longer. (#393)
- Identical theory rows that ran in parallel could dispose each other's `GetScopedService<T>()` services. (#363)

## [11.0.1] - 2026-12-31

Patch release: bug fixes, no breaking changes.

### Added
- A unit test project, `tests/Xunit.Microsoft.DependencyInjection.Tests`, covering fixture disposal,
  `TestAppSettings` entries without a file name, keyed service resolution, `TestPriorityOrderer` and
  `[Inject]` property injection (#350)

### Changed
- Documentation now calls `[Inject]` injection "property injection", describes `TestBedFactoryFixture`
  as creating service objects (not test classes) with constructor injection, adds a "Common mistakes"
  note, and states that the standard configuration order is planned to become the default in 12.0
  (#357)
- `ParallelFixtureAccessTests` moved from the examples project to the unit test project (#350)
- The PR pipeline now runs the tests, and in the release pipeline a test failure now stops the package
  from being published (#350)

### Fixed
- **A disposed fixture returned `null` services.** After `DisposeAsync()`, `GetService<T>()` and the other
  resolution methods silently built a new, empty container. They now throw `ObjectDisposedException`, however
  the fixture was disposed. Resolving services from `DisposeAsyncCore()` still works. (#384)
- **`GetScopedService<T>` returned services that were already disposed.** It disposed its scope before
  returning, so a scoped `IDisposable` such as a `DbContext` could not be used. The scope now stays alive until
  the calling test has finished, including the test class's own cleanup, or until the fixture is disposed when
  no test is running. Each call still gets its own scope. (#353)
  - Scoped services are now disposed later than before, and asynchronously, so services that only implement
    `IAsyncDisposable` work too. An exception thrown while disposing one fails the test that requested it.
  - A test that calls `GetScopedService<T>` several times now holds all of those scopes until it finishes. If a
    scoped service holds something exclusive, such as a locked file, use `GetAsyncScope()` to release it earlier.
  - Scopes of a fixture you construct yourself are released when you dispose that fixture.
  - `TestBedFixture` now implements xUnit.net's `INotifyTestLifecycleAsync`. A fixture that already implements
    that interface keeps working, but its scopes are released with the fixture rather than after each test.
  - `TestBedFixture.DisposeAsync()` now runs every cleanup step, including a derived fixture's
    `Dispose(bool)`, even if an earlier one such as `DisposeAsyncCore()` throws.

## [11.0.0] - 2026-11-20

Major release: retargets the library to .NET 11. The public API is unchanged.

### Breaking Changes
- **Upgraded to .NET 11.0.** This version targets `net11.0` exclusively. Projects on `net10.0` stay on
  10.x (#377).
- The package no longer declares dependencies on `Microsoft.Extensions.DependencyInjection.Abstractions`
  and `Microsoft.Extensions.Options`. Both ship in the .NET 11 shared framework (`Microsoft.NETCore.App`),
  so every `net11.0` project already has them and NuGet flags explicit references as redundant (NU1510).

### Changed
- Updated all Microsoft.Extensions.* packages from 10.0.11 to 11.0.0
- Updated `Microsoft.SourceLink.GitHub` from 10.0.400 to 11.0.100
- Azure Pipelines now use the .NET 11.0.100 SDK
- The CodeQL workflow installs the .NET 11 SDK with `actions/setup-dotnet`
- `xunit.v3` 4.0.0, `Microsoft.NET.Test.Sdk` and the Microsoft Testing Platform extensions are unchanged;
  they already support `net11.0`

### Migration Guide
This release requires .NET 11; stay on 10.x for .NET 10.

To migrate from version 10.x to 11.0.0:
1. Install the .NET 11.0 SDK on your development machine
2. Update your project's `TargetFramework` to `net11.0`
3. Update package reference to version 11.0.0 or later:
   ```xml
   <PackageReference Include="Xunit.Microsoft.DependencyInjection" Version="11.0.0" />
   ```
4. Keep the `test` section in `global.json` that xUnit.net v4 requires (see the 10.1.0 entry); the .NET 11
   SDK still refuses to run Microsoft Testing Platform projects through VSTest

## [10.2.0] - 2026-11-06

Minor release, no breaking changes.

### Added
- `TestBedFixture.UseStandardConfigurationPrecedence` (protected virtual, default `false`). Override and
  return `true` to load configuration in the standard .NET order: JSON files, then user secrets, then
  environment variables. The default keeps the 10.x order (user secrets, then JSON, then environment
  variables), in which `appsettings.json` overrides user secrets. The standard order is planned to become
  the default in 11.0.
- `TestBedFixture.GetServiceProviderOptions()` (protected virtual, default `null`) to build the container
  with `ValidateScopes` / `ValidateOnBuild`. Defaults are unchanged.
- `TestBedFixture` overloads that need no `ITestOutputHelper`: `GetServiceProvider()`, `GetService<T>()`,
  `GetKeyedService<T>(key)` and `GetAsyncScope()`.
- Single-argument `TestBed<TFixture>(TFixture)` and `TestBedWithDI<TFixture>(TFixture)` constructors; the
  output helper is taken from `TestContext.Current`.
- `[Inject(Required = true)]`: if the service cannot be resolved, creating the test class throws an
  `InvalidOperationException` naming the property, the service and the fixture, instead of leaving the
  property `null`.
- `TestPriorityOrderer` now also implements `ITestMethodOrderer`.

### Fixed
- **Logging went to the first test only.** The fixture builds its container once, so the `OutputLogger`s it
  created were bound to the first test's `ITestOutputHelper`, and every later test lost its log output
  without any error. Loggers created by the fixture now write to the test that is running when they log.
  `OutputLogger` and `OutputLoggerProvider` created through their public constructors behave as before.
- **`[TestOrder]` has been ignored since 10.1.0** (the xUnit.net v4 upgrade). v4 orders the methods of a class with an
  `ITestMethodOrderer` and uses `[TestCaseOrderer]` only for the cases within one method, so
  `[TestCaseOrderer(typeof(TestPriorityOrderer))]` no longer ordered methods. **Action required:** switch to
  `[TestMethodOrderer(typeof(TestPriorityOrderer))]` (or `[TestMethodOrderer<TestPriorityOrderer>]`).
- `TestPriorityOrderer` no longer throws when a test case's method cannot be found. It now reads the
  attribute from the method xUnit.net has already resolved, instead of searching every loaded assembly
  for the type.

## [10.1.0] - 2026-08-18

### Breaking Changes
- **Upgraded to xUnit.net v4** (`xunit.v3` 3.2.2 → 4.0.0). Consuming test projects must upgrade to
  `xunit.v3` 4.x as well.
- **Microsoft Testing Platform is now required to run tests.** xunit.v3 4.x runs on MTP v2, and the .NET 10
  SDK no longer runs MTP test projects through VSTest. Add a `test` section to your `global.json`:
  ```json
  { "test": { "runner": "Microsoft.Testing.Platform" } }
  ```
  Without it, `dotnet test` fails with "Testing with VSTest target is no longer supported by
  Microsoft.Testing.Platform on .NET 10 SDK and later."

### Added
- `TestBedFixture` now implements xUnit.net's `IAsyncLifetime`. Override the new
  `InitializeAsyncCore()` virtual method for asynchronous setup (starting a Testcontainer, seeding a
  database) that xUnit.net awaits before any test uses the fixture; because the container is built lazily,
  values produced there can feed the registrations in `AddServices`. The container does not exist yet
  during initialization, so services cannot be resolved from within it. See `AsyncInitFixture` and
  `AsyncInitTests` in the examples project.
- Fixtures can now use xUnit.net v4's lifecycle notification interfaces (`INotifyTestClassLifecycleAsync`
  and its siblings) for per-class setup and teardown. See `LifecycleAwareFixture` and
  `LifecycleNotificationTests` in the examples project.
- Documentation for xUnit.net v4's full test parallelization (`ParallelMode`), including what this library
  guarantees under `ParallelMode.All` and what still requires opting out.

### Fixed
- `TestBedFixture.GetServiceProvider` is now thread-safe. Previously, concurrent first access to a shared
  fixture could run `AddServices` more than once against the same `ServiceCollection` (throwing
  "Collection was modified") and build multiple `ServiceProvider` instances, so tests could observe
  different singletons. This is required for shared fixtures to work under `ParallelMode.All`.

### Changed
- `TestBedFixture.DisposeAsyncCore()` is now `virtual` with a no-op default instead of `abstract`.
  Existing overrides keep working unchanged; fixtures with nothing to clean up can delete their empty
  override. Note: a fixture that already implemented `IAsyncLifetime` by hand will get a CS0108 warning
  on its `InitializeAsync` - change it to `override` (behavior is unchanged either way).
- Updated all Microsoft.Extensions.* packages from 10.0.9 to 10.0.11
- Updated `xunit.runner.visualstudio` from 3.1.5 to 4.0.0
- Updated `Microsoft.NET.Test.Sdk` from 18.7.0 to 18.9.0
- Updated `Microsoft.SourceLink.GitHub` from 10.0.300 to 10.0.400
- Replaced `coverlet.collector` (a VSTest data collector, inert under MTP) with
  `Microsoft.Testing.Extensions.CodeCoverage`; collect coverage with `dotnet test --coverage`
- Added `Microsoft.Testing.Extensions.TrxReport` so CI can keep publishing TRX results via `--report-trx`
- Azure Pipelines now use the .NET 10.0.400 SDK and publish MTP-produced TRX results

### Migration Guide
To migrate from 10.0.x to 10.1.0:
1. Update `xunit.v3` (and `xunit.runner.visualstudio`, if referenced) to 4.0.0
2. Update package reference to version 10.1.0:
   ```xml
   <PackageReference Include="Xunit.Microsoft.DependencyInjection" Version="10.1.0" />
   ```
3. Add the `test` section shown above to `global.json`
4. In CI, replace VSTest switches: `--logger trx` → `--report-trx`,
   `--collect "XPlat Code Coverage"` → `--coverage`, and pass projects with `--project`
5. Replace any string-based `[TestCaseOrderer("Type", "Assembly")]` with `[TestCaseOrderer(typeof(T))]`
   or `[TestCaseOrderer<T>]`

## [10.0.0] - 2025-11-15

### Breaking Changes
- **Upgraded to .NET 10.0** - This version targets `net10.0` exclusively
- **Dropped support for all previous .NET versions** - .NET 9.0, 8.0, and earlier are no longer supported
- Users must upgrade to .NET 10.0 SDK to use this version

### Changed
- Updated all Microsoft.Extensions.* packages from 9.0.10 to 10.0.0
- Updated xUnit packages from 3.1.0 to 3.2.0
- Updated Microsoft.NET.Test.Sdk from 18.0.0 to 18.0.1
- Updated Azure DevOps build pipelines to use .NET 10.0.100 SDK

### Fixed
- Fixed lambda parameter naming conflict with C# `scoped` keyword in example tests

### Migration Guide
To migrate from version 9.x to 10.0.0:
1. Install .NET 10.0 SDK on your development machine
2. Update your project's `TargetFramework` to `net10.0`
3. Update package reference to version 10.0.0 or later:
   ```xml
   <PackageReference Include="Xunit.Microsoft.DependencyInjection" Version="10.0.0" />
   ```
4. Rebuild and test your project

## [9.2.2] - Previous Release
- See git history for changes prior to version 10.0.0
