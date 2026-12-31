---
name: docs-sync
description: Keep README.md, Examples.md, MIGRATION.md and the other documents in step with the public API in src/, including the compilable snippets and the matching example tests. Use after changing anything public in src/ or when docs and code look out of step.
---

# Docs sync

This library documents its public surface in prose *and* in copy-pasteable C# snippets
spread across several documents. A change to `src/` that stops at the code leaves the
documentation quietly wrong for NuGet consumers.

## The documentation set

| File | Covers |
|------|--------|
| `README.md` | Installation, quick start, a short guide to each feature, the comparison with Xunit.DependencyInjection, versions, troubleshooting. Also the readme of the main package on nuget.org |
| `FIXTURES.md` | Members of a fixture to override, async setup, cleanup, sharing setup, validation, logging |
| `CONSTRUCTOR_INJECTION.md` | The rules of constructor injection into test classes, and creating objects with `ActivatorUtilities` |
| `HOST_FIXTURES.md` | `TestBedHostFixture` and `TestBedWebApplicationFixture<TProgram>` |
| `XUNIT_V4.md` | Microsoft Testing Platform, parallel tests, lifecycle hooks |
| `MIGRATION.md` | From the locator pattern, changed defaults, removed APIs and their replacements |
| `Examples.md` | Worked examples for each feature, with little prose |
| `src/Xunit.Microsoft.DependencyInjection.AspNetCore/README.md` | The readme of the second package on nuget.org |
| `DIAGNOSTICS.md` | Every analyzer rule. The rules' help links point to its `xudi…` anchors, so keep those |
| `examples/Xunit.Microsoft.DependencyInjection.ExampleTests/` | The runnable counterpart of the snippets. Those for ASP.NET Core are in `examples/Xunit.Microsoft.DependencyInjection.AspNetCore.ExampleTests/` |
| `.github/copilot-instructions.md` | Quotes a few snippets and the project structure |

Explain each topic in one place and link to it from the others.

## What to check

1. **Signatures.** Every method quoted in the docs still exists with that exact
   signature - `GetService<T>`, `GetKeyedService<T>`, `GetScopedService<T>`,
   `GetAsyncScope`, `AddServices`, `GetTestAppSettings`, and the
   `[Inject]` / `[ServiceData]` / `[EnableConstructorInjection]` / `[TestOrder]` attributes.
   Only `MIGRATION.md`, `DIAGNOSTICS.md` and the migration sections of `README.md` mention members that were
   removed (`XUDI0001` in 12.x).
2. **Snippets compile.** The snippets mirror real types in the examples project. When a
   snippet changes, the corresponding file under `examples/` usually changes with it.
3. **Feature parity.** A new public feature needs all of these: an entry in `README.md`, the
   details in the document for its topic, a worked example in `Examples.md`, and a test in the
   examples project. `[ServiceData]` is the reference case: `ServiceDataTests.cs`, *Theory data
   from services* in `README.md` and `Examples.md`.
4. **XML docs.** Public members in `src/` carry `///` comments; CS1591 is intentionally
   not suppressed because the generated `.xml` is packed into the NuGet package.
5. **Dependency versions quoted in docs.** `README.md` shows a
   `<PackageReference Include="xunit.v3" ... />` sample - it should match the version
   pinned in `Directory.Packages.props`.
6. **Links in `README.md`.** nuget.org does not resolve relative links, so links from it to
   other files are absolute (`https://github.com/Umplify/xunit-dependency-injection/blob/main/...`).
7. **Anchors that published packages link to.** Exception messages, compiler warnings and older
   readmes contain these, so they must keep working. If a heading changes, put an
   `<a id="..."></a>` before it; if a section moves, leave a heading with a link.
   - `README.md`: `#migrating-to-120`, `#deprecated-apis`, `#replacing-testbedfactoryfixture`,
     `#testing-an-aspnet-core-application`, `#testing-an-application-built-on-the-generic-host`,
     `#constructor-injection-into-test-classes-preview`, `#a-scope-for-each-test`,
     `#a-scope-for-each-test-preview`, `#theory-data-from-services`
   - `DIAGNOSTICS.md`: every `#xudi...`

Leave the compatibility notes under *Versions* in `README.md` alone (such as "up to 9.0.5") -
those describe past releases, not the current one.

## Verify

```bash
dotnet build src/Xunit.Microsoft.DependencyInjection.sln
dotnet test examples/Xunit.Microsoft.DependencyInjection.ExampleTests
dotnet test examples/Xunit.Microsoft.DependencyInjection.AspNetCore.ExampleTests
```

Report which documents you changed and which snippets you verified against real code.
