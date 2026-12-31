# Xunit Dependency Injection Library for .NET 10 and .NET 11

Xunit Dependency Injection is a .NET library that brings Microsoft's dependency injection container to Xunit by leveraging Xunit's fixture pattern. This library enables dependency injection in xUnit tests using familiar Microsoft.Extensions.DependencyInjection patterns. It is published to NuGet, so anything public in `src/` is consumed by other projects.

`CLAUDE.md` in the repository root records the project conventions. Read it too.

## Working Effectively

### Prerequisites
- .NET 11.0 SDK (the pipelines pin 11.0.100), which builds both target frameworks, `net10.0` and `net11.0`. Running the `net10.0` tests also needs the .NET 10 runtime, including ASP.NET Core. The repository includes `dotnet-install.sh` if you need to install it.
- The tests use xUnit v3 on Microsoft Testing Platform, which `global.json` opts in to. xUnit v2 APIs and VSTest switches such as `--filter` and `--logger` do not apply.

### Build and Test Commands
Run these from the repository root:
```bash
dotnet build src/Xunit.Microsoft.DependencyInjection.sln   # library, analyzers, unit tests and example tests
dotnet test tests/Xunit.Microsoft.DependencyInjection.Tests
dotnet test tests/Xunit.Microsoft.DependencyInjection.Analyzers.Tests
dotnet test tests/Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests
dotnet test tests/Xunit.Microsoft.DependencyInjection.AspNetCore.Tests
dotnet test examples/Xunit.Microsoft.DependencyInjection.ExampleTests
dotnet test examples/Xunit.Microsoft.DependencyInjection.AspNetCore.ExampleTests
dotnet pack src/Xunit.Microsoft.DependencyInjection.csproj --configuration Release
dotnet pack src/Xunit.Microsoft.DependencyInjection.AspNetCore/Xunit.Microsoft.DependencyInjection.AspNetCore.csproj --configuration Release
```

### Code Quality and Formatting
- **Format code**: `dotnet format src/Xunit.Microsoft.DependencyInjection.sln`
- **Verify formatting**: `dotnet format src/Xunit.Microsoft.DependencyInjection.sln --verify-no-changes`
- `src/.editorconfig` uses tabs and CRLF line endings
- XML documentation is mandatory on public members in `src/`
- Package versions are pinned in `Directory.Packages.props`, never in a csproj; `Microsoft.Extensions.*` has one version per target framework

## Understanding Test Patterns

The library supports multiple dependency injection approaches. The snippets are excerpts from the example tests.

### 1. Traditional Fixture-Based (`MinimalConstructorTests.cs`)
```csharp
public class MinimalConstructorTestBedTests(TestProjectFixture fixture) : TestBed<TestProjectFixture>(fixture)
{
    [Fact]
    public async Task ResolvesThroughTheFixture()
    {
        var calculator = _fixture.GetService<ICalculator>()!;

        Assert.Equal(80, await calculator.AddAsync(5, 3));
    }
}
```

### 2. Property Injection (Recommended, `MinimalConstructorTests.cs`)
```csharp
public class MinimalConstructorTests(TestProjectFixture fixture) : TestBedWithDI<TestProjectFixture>(fixture)
{
    [Inject]
    private ICalculator? Calculator { get; set; }

    [Fact]
    public void PropertiesAreInjected() => Assert.NotNull(Calculator);
}
```

`[Inject]` works only on properties that have a setter (not on fields), and only in classes deriving from `TestBedWithDI<TFixture>`.

### 3. Creating Objects with Constructor Injection (`CreateInstanceTests.cs`)
`ActivatorUtilities` creates objects whose class is not registered, with services from a scope of the fixture. It does not create test classes.
```csharp
await using var scope = _fixture.GetAsyncScope();
var simpleService = ActivatorUtilities.CreateInstance<SimpleService>(scope.ServiceProvider);
```

The fixture methods that took an `ITestOutputHelper`, and `TestBedFactoryFixture`, were removed in 13.0. Use the overloads without it, such as `_fixture.GetService<T>()`, and `ActivatorUtilities`. Only `MIGRATION.md`, `DIAGNOSTICS.md` and the migration sections of `README.md` still name the removed ones, for users who upgrade. `XUDI0001` was their warning in 12.x: do not reuse that ID.

### 4. Constructor Injection (Preview, `ConstructorInjectionTests.cs`)
`[assembly: EnableConstructorInjection]` turns it on for a test project. The attribute is experimental, so it needs `#pragma warning disable XUDI0002`. Services come from the class, collection or assembly fixture.
```csharp
public class ConstructorInjectionTests(ICalculator calculator, [FromKeyedServices("Porsche")] ICarMaker porsche)
{
    [Fact]
    public void KeyedServiceIsInjected() => Assert.Equal("Porsche", porsche.Manufacturer);
}
```

## Validation

After making any changes to the library code:
1. Build the solution and check that there are no warnings
2. Run the four test projects and check that every test passes
3. Run `dotnet format`
4. Run `dotnet pack` to ensure the library can be packaged

## Project Structure

- `src/` - Main library source code
  - `Abstracts/` - Base classes for fixtures (`TestBedFixture`, `TestBedHostFixture`) and test classes (`TestBed`, `TestBedWithDI`)
  - `Attributes/`, `Logging/`, `TestsOrder/`
  - `Xunit.Microsoft.DependencyInjection.AspNetCore/` - The second package, with the fixture for ASP.NET Core applications. It uses internals of the main package
  - `Directory.Build.props` - The version and the metadata of both packages
- `analyzers/Xunit.Microsoft.DependencyInjection.Analyzers/` - Roslyn analyzers, packed into the library's package
- `tests/Xunit.Microsoft.DependencyInjection.Tests/` - Unit tests of library behaviour
- `tests/Xunit.Microsoft.DependencyInjection.Analyzers.Tests/` - Unit tests of the analyzers
- `tests/Xunit.Microsoft.DependencyInjection.ConstructorInjection.Tests/` - Unit tests of constructor injection into test classes, in an assembly that turns it on
- `tests/Xunit.Microsoft.DependencyInjection.AspNetCore.Tests/` - Unit tests of the second package, with the applications in `tests/TestApps/`
- `examples/Xunit.Microsoft.DependencyInjection.ExampleTests/` - Working examples, one test class per feature, and the source of the documentation snippets
- `examples/Xunit.Microsoft.DependencyInjection.AspNetCore.ExampleTests/` - The same for the second package. It tests `examples/ExampleWebApp/`
- `README.md` - Entry point of the documentation, and the readme of the package on nuget.org, so its links to other files are absolute
- `FIXTURES.md`, `CONSTRUCTOR_INJECTION.md`, `HOST_FIXTURES.md`, `XUNIT_V4.md`, `MIGRATION.md`, `DIAGNOSTICS.md`, `Examples.md` - Documentation of the public API by topic
- `azure-pipeline-PR.yml` - Azure Pipelines PR validation
- `azure-pipelines.yml` - Azure Pipelines release; packs and pushes to nuget.org on a tag
- `.github/workflows/` - GitHub Actions for CodeQL and repository housekeeping
- `.vscode/` - VS Code configuration

## Common Development Tasks

### Adding New Features
1. Modify source code in `src/`
2. Add unit tests in `tests/` and an example test class in `examples/`
3. Update the documentation that quotes the example
4. Build, test and format

Both pipelines run the unit, analyzer and example tests, and in the release pipeline a failure blocks publishing.
