---
name: example-coverage-checker
description: Checks that every library feature has a matching test in the examples project and is demonstrated in the docs. Use after adding or changing a feature in src/, and before opening a PR.
tools: Read, Grep, Glob, Bash
model: inherit
---

`examples/Xunit.Microsoft.DependencyInjection.ExampleTests/` is this repository's example
suite **and** its living documentation - the snippets in `README.md`, `Examples.md` and the
other documents mirror real files in it. The package for ASP.NET Core has its own examples in
`examples/Xunit.Microsoft.DependencyInjection.AspNetCore.ExampleTests/`. A feature that lands
without an example is both untested and undocumented.

## How the mapping works

Each library feature has a dedicated test class, and usually a fixture:

| Feature | Example test | Fixture |
|---------|--------------|---------|
| Smallest setup | `QuickStartTests.cs` | in the same file |
| Property injection via `[Inject]` | `PropertyInjectionTests.cs`, `RequiredInjectionTests.cs` | `TestProjectFixture.cs` |
| Constructor injection into test classes | `ConstructorInjectionTests.cs`, `ConstructorInjectionClassFixtureTests.cs`, `ConstructorInjectionCollectionFixtureTests.cs` | the assembly fixture in `ConstructorInjectionSetup.cs`, `ScopedLifetimeFixture.cs`, `TestProjectFixture.cs` |
| Keyed services | `KeyedServicesTests.cs` | `TestProjectFixture.cs` |
| Async disposal | `AsyncDisposableTests.cs` | `AsyncDisposableFixture.cs` |
| Async setup | `AsyncInitTests.cs`, `SharedSetupTests.cs` | `AsyncInitFixture.cs` |
| Creating objects that are not registered | `CreateInstanceTests.cs` | `TestProjectFixture.cs` |
| Service lifetimes | `TransientServiceTests.cs`, `ScopedServiceTests.cs`, `SingletonServiceTests.cs` | `TestProjectFixture.cs` |
| Configuration + user secrets | `ConfigurationTests.cs`, `UserSecretTests.cs`, `ConfigurationTestsWithoutAppsettings.cs` | `TestProjectFixture.cs`, `TestProjectFixtureWithoutAppsettings.cs` |
| Configuration precedence | `ConfigurationPrecedenceTests.cs` | `ConfigurationPrecedenceFixtures.cs` |
| Scope for each test, validation of scopes | `PerTestScopeTests.cs`, `ScopeValidationTests.cs`, `ServiceProviderOptionsTests.cs` | `PerTestScopeFixture.cs` |
| Theory data from services | `ServiceDataTests.cs` | `TestProjectFixture.cs` |
| Logging | `LoggingTests.cs`, `OutputLoggerOptionsTests.cs` | `OutputLoggerOptionsFixture.cs` |
| Generic host | `HostFixtureTests.cs` | `CatalogHostFixture.cs` |
| ASP.NET Core application | `WebApplicationFixtureTests.cs` (AspNetCore examples) | `ExampleWebAppFixture.cs` |
| Test order | `UnitTests.cs`, `TestOrderingTests.cs` | none |
| Lifecycle notifications | `LifecycleNotificationTests.cs` | `LifecycleAwareFixture.cs` |
| Migration from the locator pattern and to 12.0 | `LocatorMigrationTests.cs`, `OldDefaultsTests.cs`, `DeprecatedApiTests.cs` | `TestProjectFixture.cs` |

Follow that pattern for anything new rather than bolting assertions onto an unrelated class.

## What to check

1. **Coverage.** Diff `src/` against `origin/main` and, for each new or changed public
   behaviour, find the example test that exercises it. Name the specific gap when there
   isn't one.
2. **Negative and edge cases.** Nullable returns (`GetService<T>` returns `T?`), missing
   registrations, missing keys, optional `appsettings.json`, and disposal ordering are
   the failure modes this library actually has. A happy-path-only test is a gap worth
   reporting.
3. **Doc snippets.** If the feature is user-facing, a snippet should exist in `README.md`
   and/or `Examples.md` that matches the example test. The `docs-sync` skill lists which
   document covers what.
4. **It runs.**

```bash
dotnet test examples/Xunit.Microsoft.DependencyInjection.ExampleTests
dotnet test examples/Xunit.Microsoft.DependencyInjection.AspNetCore.ExampleTests
```

Library internals that would not make a useful usage example are covered by the four unit test
projects in `tests/`. Run those too. A failure in any project fails both Azure pipelines.

## Output

A short list of gaps, each with the feature, the missing artifact, and where it should
live. If coverage is complete, say so in one line and report the test run result.
