# Xunit.Microsoft.DependencyInjection

Microsoft dependency-injection container for xUnit, shipped as two NuGet packages:
[`Xunit.Microsoft.DependencyInjection`](https://www.nuget.org/packages/Xunit.Microsoft.DependencyInjection/)
and, for ASP.NET Core applications, `Xunit.Microsoft.DependencyInjection.AspNetCore`. **This is a published
library** - anything public in `src/` is consumed by projects outside this repository.

## Layout

| Path | What it is |
|------|------------|
| `src/` | The main package. `Abstracts/` holds the base classes users derive from, plus `Attributes/`, `Logging/`, `TestsOrder/` |
| `src/Xunit.Microsoft.DependencyInjection.AspNetCore/` | The second package, with `TestBedWebApplicationFixture<TProgram>`. It uses internals of the main one, so it depends on exactly the same version |
| `src/Directory.Build.props` | The version and the NuGet metadata of both packages |
| `analyzers/Xunit.Microsoft.DependencyInjection.Analyzers/` | Roslyn analyzers (`netstandard2.0`), packed into the main package under `analyzers/dotnet/cs`, never a package of their own |
| `examples/Xunit.Microsoft.DependencyInjection.ExampleTests/` | Example tests *and* the source of the documentation snippets - one test class per feature |
| `examples/Xunit.Microsoft.DependencyInjection.AspNetCore.ExampleTests/` | The same for the second package. It tests `examples/ExampleWebApp/` |
| `tests/Xunit.Microsoft.DependencyInjection.Tests/` | Unit tests for library behaviour that does not make a useful usage example |
| `tests/Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests/` | The same for constructor injection, which is turned on for a whole assembly |
| `tests/Xunit.Microsoft.DependencyInjection.Analyzers.Tests/` | Unit tests of the analyzers |
| `tests/Xunit.Microsoft.DependencyInjection.AspNetCore.Tests/` | Unit tests of the second package, with the applications in `tests/TestApps/` |
| `Directory.Packages.props` | Central package management - **all** versions are pinned here, never in a csproj |
| `azure-pipelines.yml` | Release pipeline; packs both packages and pushes them to nuget.org on a tag |
| `azure-pipeline-PR.yml` | PR validation pipeline |

## Build and test

```bash
dotnet build src/Xunit.Microsoft.DependencyInjection.sln     # covers every project
dotnet test tests/Xunit.Microsoft.DependencyInjection.Tests
dotnet test tests/Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests
dotnet test tests/Xunit.Microsoft.DependencyInjection.Analyzers.Tests
dotnet test tests/Xunit.Microsoft.DependencyInjection.AspNetCore.Tests
dotnet test examples/Xunit.Microsoft.DependencyInjection.ExampleTests
dotnet test examples/Xunit.Microsoft.DependencyInjection.AspNetCore.ExampleTests
```

Both packages target `net10.0` and `net11.0`, on **xUnit v3** (`xunit.v3.extensibility.core`).
xUnit v2 APIs do not apply here. Building needs the .NET 11 SDK; running the `net10.0` tests also
needs the .NET 10 runtime, including the one of ASP.NET Core. `dotnet test` runs both frameworks; add
`-f net10.0` for one. The tests run on Microsoft Testing Platform (`global.json`), which rejects VSTest
switches such as `--filter` and `--logger`.

## Conventions that are easy to get wrong

- **XML docs are mandatory on public members.** `GenerateDocumentationFile` is on and
  CS1591 is deliberately *not* suppressed, because the generated `.xml` is packed for
  NuGet consumers. A missing `/// <summary>` is a real defect, not a nit.
- **`src/.editorconfig` uses tabs and CRLF.** Run `dotnet format` rather than formatting
  by hand; the `PostToolUse` hook in `.claude/settings.json` does this automatically.
- **New dependencies go in `Directory.Packages.props`**, then a bare
  `<PackageReference Include="..." />` in the csproj. `Microsoft.Extensions.*` packages are
  listed there once per framework: 10.0.x for `net10.0`, 11.0.x for `net11.0`. So is
  `Microsoft.AspNetCore.Mvc.Testing`.
- **A feature is not done without an example test.** Add a test class under `examples/`
  following the existing one-class-per-feature pattern, and update the docs that quote it.
- **An analyzer rule is a warning only if the injection cannot work** and nothing else can supply the
  value, otherwise Info: rules reach users in minor releases. A new rule needs a row in `AnalyzerReleases.Unshipped.md`, a section
  in `DIAGNOSTICS.md` and tests in `tests/Xunit.Microsoft.DependencyInjection.Analyzers.Tests`. IDs
  start at `XUDI1001`; `XUDI0xxx` belongs to the library.
- **Changing a default or removing something public waits for a major version**, after a minor or
  major version in which it was opt-in or `[Obsolete]`. The rules are in epic #374.
- **`XUDI0001` is taken.** 12.x reported it for APIs that 13.0 removed: the fixture methods that took an
  `ITestOutputHelper`, and `TestBedFactoryFixture`. Use a new ID for the next deprecation. Only the migration
  sections of the docs still name those APIs.
- **There is no `Startup` class, on purpose.** The fixture is the single place for services,
  configuration, secrets and async setup, and test code always names it.
- **The version number is hard-coded in three places** - `src/Directory.Build.props` and both
  Azure pipelines - plus the README. Use the `release-prep` skill when bumping it.
- **All six test projects gate the pipelines.** A failure fails the PR build, and in
  `azure-pipelines.yml` it stops the push to nuget.org, so run them all locally.
- **A new project must be added to both pipelines.** They list the projects to restore, build and
  test one by one.

## Documentation

`README.md` is the entry point and also the readme of the main package on nuget.org. Details are in
`FIXTURES.md`, `CONSTRUCTOR_INJECTION.md`, `HOST_FIXTURES.md`, `XUNIT_V4.md`, `MIGRATION.md`,
`DIAGNOSTICS.md` and `Examples.md`. Changing the public surface means changing these too - the
`docs-sync` skill lists what covers what, and which anchors must not change.

The compatibility notes under *Versions* in `README.md` (such as "up to 9.0.5") are historical
and should not be bumped with the version.

## Claude Code setup in this repo

- `.claude/skills/release-prep` - version bump across every site, invoked with `/release-prep`
- `.claude/skills/docs-sync` - keep docs and public API in step
- `.claude/agents/public-api-reviewer` - breaking-change and semver review
- `.claude/agents/example-coverage-checker` - feature-to-example coverage
- `.claude/hooks/post-edit-cs.sh` - formats edited C# and flags missing public XML docs
- `.mcp.json` - NuGet MCP server, for target-framework-aware package version updates
