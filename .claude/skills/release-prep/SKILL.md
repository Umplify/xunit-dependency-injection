---
name: release-prep
description: Bump the library version across every place it is hard-coded (Directory.Build.props, both Azure pipelines, CHANGELOG, README), then verify no stale version strings remain. Use when cutting a new release of Xunit.Microsoft.DependencyInjection and its AspNetCore package.
disable-model-invocation: true
---

# Release prep

The version of both packages lives in **three independent places** that are not derived from
one another, plus documentation that quotes it. They drift: `README.md` once advertised
`Version="9.2.0"` while the library shipped `10.0.5`.

The two packages are only released together, with the same version, because
`Xunit.Microsoft.DependencyInjection.AspNetCore` uses internals of the main package.

Take the target version as `MAJOR.MINOR.PATCH` from the user. If they did not give one,
read the current version from `src/Directory.Build.props` and ask which part to bump.

## 1. Update the version sites

Every one of these must be changed - none of them read from the others:

| File | What to change |
|------|----------------|
| `src/Directory.Build.props` | `<Version Condition="'$(Version)' == ''">`. This is the one that decides the version of the packages: the Azure pack task ignores the `/p:Version` it is given |
| `azure-pipelines.yml` | `Major` / `Minor` / `Revision` variables (release + nuget.org push) |
| `azure-pipeline-PR.yml` | `Major` / `Minor` / `Patch` variables |
| `README.md` | the `PackageReference` sample under *Installation* |
| `CHANGELOG.md` | new entry at the top |

Also refresh `<Copyright>` in `src/Directory.Build.props` if the year has rolled over.

## 2. Write the CHANGELOG entry

Format is [Keep a Changelog](https://keepachangelog.com/en/1.0.0/); the project follows
semver. Build the entry from the commits since the last release:

```bash
git log --oneline "$(git describe --tags --abbrev=0)"..HEAD
```

If a version was merged but not tagged yet, start from its release commit instead: the newest entry in
`CHANGELOG.md` tells which one it was. Pull requests have their entry in the body, under "Changelog".

Group under `### Added` / `### Changed` / `### Deprecated` / `### Removed` / `### Fixed` /
`### Breaking Changes`. A major bump **must** also carry a `### Migration Guide` section - see
the `10.0.0` entry for the shape to copy.

If `analyzers/Xunit.Microsoft.DependencyInjection.Analyzers/AnalyzerReleases.Unshipped.md` lists rules, move
them to `AnalyzerReleases.Shipped.md` under a `## Release MAJOR.MINOR.PATCH` heading.

## 3. Do not touch the historical compatibility notes

The section *Versions* in `README.md` is history, not the current version:

* "For **xUnit** packages use ... **up to** 9.0.5", and the lines for xUnit.v3 3.x and 4.x
* "For **.NET 10.0** use ... **10.x**, or **11.1.0 and later**", and the line for .NET 11.0
* the table of when features were added

These stay as they are; the table gets a row if the release adds features. Only bump the copy-paste `PackageReference` sample.

## 4. Verify

```bash
dotnet build src/Xunit.Microsoft.DependencyInjection.sln -c Release
dotnet test tests/Xunit.Microsoft.DependencyInjection.Tests -c Release --no-build
dotnet test tests/Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests -c Release --no-build
dotnet test tests/Xunit.Microsoft.DependencyInjection.Analyzers.Tests -c Release --no-build
dotnet test tests/Xunit.Microsoft.DependencyInjection.AspNetCore.Tests -c Release --no-build
dotnet test examples/Xunit.Microsoft.DependencyInjection.ExampleTests -c Release --no-build
dotnet test examples/Xunit.Microsoft.DependencyInjection.AspNetCore.ExampleTests -c Release --no-build
dotnet list src/Xunit.Microsoft.DependencyInjection.sln package --vulnerable --include-transitive
dotnet pack src/Xunit.Microsoft.DependencyInjection.csproj -c Release -o <TEMP_DIR>
dotnet pack src/Xunit.Microsoft.DependencyInjection.AspNetCore/Xunit.Microsoft.DependencyInjection.AspNetCore.csproj -c Release -o <TEMP_DIR>
```

Do not pass a version to `dotnet pack`, so that it shows what the pipeline will produce. Check that:

* both `.nupkg` files have the new version, and `lib/net10.0` and `lib/net11.0`
* the main one contains `analyzers/dotnet/cs/Xunit.Microsoft.DependencyInjection.Analyzers.dll`
* the other one depends on exactly the same version, `[MAJOR.MINOR.PATCH]`, of the main one

Then confirm nothing stale is left behind:

```bash
git grep -n "<OLD_VERSION>" -- '*.csproj' '*.props' '*.yml' '*.md' ':!CHANGELOG.md'
```

Only `AnalyzerReleases.Shipped.md` and sentences that say since when something exists may be left.

Report the pack output (`.nupkg` + `.snupkg`) and the grep result before handing back.
The release itself is published by `azure-pipelines.yml` on a tag push - do not push
tags or publish to nuget.org yourself unless explicitly asked. The tag belongs on the commit
that merged the release into `main`, which may no longer be the newest one. If the pipeline
pushed only the main package, do not run it again: push the other one from its `packages` artifact.
