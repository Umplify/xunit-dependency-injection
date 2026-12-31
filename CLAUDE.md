# Xunit.Microsoft.DependencyInjection

Microsoft dependency-injection container for xUnit, shipped as the
[`Xunit.Microsoft.DependencyInjection`](https://www.nuget.org/packages/Xunit.Microsoft.DependencyInjection/)
NuGet package. **This is a published library** - anything public in `src/` is consumed by
projects outside this repository.

## Layout

| Path | What it is |
|------|------------|
| `src/` | The packaged library. `Abstracts/` holds the base classes users derive from, plus `Attributes/`, `Logging/`, `TestsOrder/` |
| `analyzers/Xunit.Microsoft.DependencyInjection.Analyzers/` | Roslyn analyzers (`netstandard2.0`), packed into the library's package under `analyzers/dotnet/cs`, never a package of their own |
| `examples/Xunit.Microsoft.DependencyInjection.ExampleTests/` | Example tests *and* the source of the documentation snippets - one test class per feature |
| `tests/Xunit.Microsoft.DependencyInjection.Tests/` | Unit tests for library behaviour that does not make a useful usage example |
| `Directory.Packages.props` | Central package management - **all** versions are pinned here, never in a csproj |
| `azure-pipelines.yml` | Release pipeline; packs and pushes to nuget.org on a tag |
| `azure-pipeline-PR.yml` | PR validation pipeline |

## Build and test

```bash
dotnet build src/Xunit.Microsoft.DependencyInjection.sln     # covers every project
dotnet test tests/Xunit.Microsoft.DependencyInjection.Tests
dotnet test examples/Xunit.Microsoft.DependencyInjection.ExampleTests
dotnet test tests/Xunit.Microsoft.DependencyInjection.Analyzers.Tests
```

Targets `net10.0` and `net11.0` in one package, on **xUnit v3** (`xunit.v3.extensibility.core`).
xUnit v2 APIs do not apply here. Building needs the .NET 11 SDK; running the `net10.0` tests also
needs the .NET 10 runtime. `dotnet test` runs both frameworks; add `-f net10.0` for one.

## Conventions that are easy to get wrong

- **XML docs are mandatory on public members.** `GenerateDocumentationFile` is on and
  CS1591 is deliberately *not* suppressed, because the generated `.xml` is packed for
  NuGet consumers. A missing `/// <summary>` is a real defect, not a nit.
- **`src/.editorconfig` uses tabs and CRLF.** Run `dotnet format` rather than formatting
  by hand; the `PostToolUse` hook in `.claude/settings.json` does this automatically.
- **New dependencies go in `Directory.Packages.props`**, then a bare
  `<PackageReference Include="..." />` in the csproj. `Microsoft.Extensions.*` packages are
  listed there once per framework: 10.0.x for `net10.0`, 11.0.x for `net11.0`.
- **A feature is not done without an example test.** Add a test class under `examples/`
  following the existing one-class-per-feature pattern, and update the docs that quote it.
- **An analyzer rule is a warning only if the injection cannot work** and nothing else can supply the
  value, otherwise Info: rules reach users in minor releases. A new rule needs a row in `AnalyzerReleases.Unshipped.md`, a section
  in `DIAGNOSTICS.md` and tests in `tests/Xunit.Microsoft.DependencyInjection.Analyzers.Tests`. IDs
  start at `XUDI1001`; `XUDI0xxx` belongs to the library.
- **The version number is hard-coded in three places** - the csproj and both Azure
  pipelines - plus the docs. Use the `release-prep` skill when bumping it.
- **Both test projects gate the pipelines.** A failure fails the PR build, and in
  `azure-pipelines.yml` it stops the push to nuget.org, so run both locally.

## Documentation

`README.md`, `Examples.md` and `CONSTRUCTOR_INJECTION.md` document the public API in prose
and in compilable snippets. Changing the public surface means changing these too - the
`docs-sync` skill lists what covers what.

The xUnit-compatibility notes in `README.md` ("up to 9.0.5", "from 9.1.0") are historical
and should not be bumped with the version.

## Claude Code setup in this repo

- `.claude/skills/release-prep` - version bump across every site, invoked with `/release-prep`
- `.claude/skills/docs-sync` - keep docs and public API in step
- `.claude/agents/public-api-reviewer` - breaking-change and semver review
- `.claude/agents/example-coverage-checker` - feature-to-example coverage
- `.claude/hooks/post-edit-cs.sh` - formats edited C# and flags missing public XML docs
- `.mcp.json` - NuGet MCP server, for target-framework-aware package version updates
