# Fixtures

A fixture registers the services of your tests, and owns their container. It derives from `TestBedFixture` and has to
implement one method:

```csharp
public class GreeterFixture : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton<IGreeter, Greeter>();
}
```

The README shows [how test classes use it](README.md#quick-start). For applications built on the generic host or on ASP.NET
Core, there are [other base classes](HOST_FIXTURES.md).

## Members to override

| Member | Purpose | Default |
| ------ | ------- | ------- |
| `AddServices(services, configuration)` | Registers services | None: you have to implement it |
| `GetTestAppSettings()` | [JSON files to load](README.md#configuration-and-user-secrets) | No files |
| `AddUserSecrets(configurationBuilder)` | [User secrets](README.md#configuration-and-user-secrets) | None |
| `UseStandardConfigurationPrecedence` | The order of the configuration sources | `true` (`false` before 12.0): user secrets override JSON files |
| `InitializeAsyncCore()` | [Asynchronous setup](#asynchronous-setup) before the container is built | Does nothing |
| `DisposeAsyncCore()` | Asynchronous [cleanup](#cleanup) of what the fixture has created | Does nothing |
| `UsePerTestScope` | [A scope for each test](README.md#a-scope-for-each-test) | `true` (`false` before 12.0) |
| `GetServiceProviderOptions()` | [Validation of the container](#validating-the-container) | `ValidateScopes = true` (`null` before 12.0, and in the fixtures for applications) |
| `ConfigureOutputLogger(options)` | [Options of the logger](#logger-options) that writes to the test output | See there |
| `AddLoggingProvider(loggingBuilder, loggerProvider)` | [Other logging providers](#using-another-logging-provider) | Adds the one for the test output |

## Asynchronous setup

Override `InitializeAsyncCore()` to do something asynchronous first, for example to start a container with Testcontainers.
xUnit.net awaits it once, before the first test that uses the fixture. The service container is built after that, so
`AddServices` can use the results:

```csharp
public class AsyncInitFixture : TestBedFixture
{
    private string? _connectionString;

    protected override async ValueTask InitializeAsyncCore()
    {
        // Stands in for genuinely asynchronous work: starting a Testcontainer,
        // seeding a database, fetching configuration from a remote source, etc.
        await Task.Yield();
        _connectionString = "Server=initialized-async";
    }

    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton(new AsyncInitOptions(_connectionString
            ?? throw new InvalidOperationException("InitializeAsyncCore must complete before AddServices runs.")));
}
```

`InitializeAsyncCore()` cannot use services, because the container does not exist yet. See `AsyncInitTests.cs` in the
examples project.

## Cleanup

**Services.** The container disposes the services it has created, also those that only implement `IAsyncDisposable`. What was
resolved in the scope of a test is disposed after that test, and everything else with the fixture.

**What the fixture has created.** Override `DisposeAsyncCore()` in the fixture. Services can still be resolved there.

**What a test has created.** Override `Clear()` in a test class derived from `TestBed` or `TestBedWithDI`. It runs once after
each test:

```csharp
public class ClearTests(TestProjectFixture fixture) : TestBed<TestProjectFixture>(fixture)
{
    private readonly string _file = Path.GetTempFileName();

    // [Fact] methods that use _file

    protected override void Clear() => File.Delete(_file);
}
```

For asynchronous cleanup, override `DisposeAsyncCore()` in the test class, which runs first. Every step runs even if
another one throws, and an exception fails the test.

Before 11.1, `Clear()` and `Dispose(bool)` overrides of a test class were skipped. If you call `Clear()` yourself to work
around that, remove the call, or it runs twice.

See `ClearTests.cs` and `AsyncDisposableTests.cs` in the examples project.

## Sharing setup between test classes

Each test class gets its own instance of the fixture, and so its own container and singletons. There are two ways to share.

**Share only what is expensive.** Put it into a collection fixture. The fixture that registers the services takes it in its
constructor:

```csharp
[CollectionDefinition(Name)]
public class DatabaseCollection : ICollectionFixture<DatabaseServer>
{
    public const string Name = "Database";
}

/// <summary>Each test class has a container of its own, but all of them use the server of the collection.</summary>
public class DatabaseFixture(DatabaseServer server) : TestBedFixture
{
    protected override void AddServices(IServiceCollection services, IConfiguration configuration)
        => services.AddSingleton(server);
}

[Collection(DatabaseCollection.Name)]
public class CustomerTableTests(DatabaseFixture fixture, DatabaseServer server) : TestBedWithDI<DatabaseFixture>(fixture)
{
    [Inject]
    private DatabaseServer Injected { get; set; } = null!;

    [Fact]
    public void TheServerIsTheOneOfTheCollection() => Assert.Same(server, Injected);
}
```

`DatabaseServer` can implement `IAsyncLifetime` to start asynchronously. The container does not dispose it, because it was
registered as an instance. Test classes in one collection do not run in parallel. To share it without that, declare it for
the whole assembly, with `[assembly: AssemblyFixture(typeof(DatabaseServer))]`. See `SharedSetupTests.cs`.

**Share the container.** With [constructor injection](CONSTRUCTOR_INJECTION.md#which-fixture-supplies-the-services), a
collection or the assembly can declare the `TestBedFixture` itself. Its classes then share the container and the singletons.
Classes derived from `TestBed` or `TestBedWithDI` cannot do this. They always have a fixture of their own, even if their
collection declares the same one.

## Validating the container

`GetServiceProviderOptions()` returns the checks of the container:

- `ValidateScopes` refuses to resolve a scoped service from the root container, or into a singleton. It is on by default from
  12.0. [Scopes are validated](MIGRATION.md#scopes-are-validated) explains the errors, and how to turn it off.
- `ValidateOnBuild` reports missing dependencies when the container is built. It is off by default.

The options you return replace the default ones, so set both:

```csharp
protected override ServiceProviderOptions? GetServiceProviderOptions()
    => new() { ValidateScopes = true, ValidateOnBuild = true };
```

See `ScopeValidationTests.cs` and `ServiceProviderOptionsTests.cs`.

## Getting services from the fixture

| Method | Returns |
| ------ | ------- |
| `GetService<T>()` | A service from the root container, or `null` if it is not registered. Scoped services are refused |
| `GetKeyedService<T>("key")` | The same for a keyed service |
| `GetScopedService<T>()` | A service from a new scope for each call |
| `GetAsyncScope()` | A new scope, which you dispose yourself. Use it to get several services from one scope, scoped services with a key, or to release them early |
| `GetServiceProvider()` | The root container |

The scope of `GetScopedService<T>()` is disposed when the test that made the call has finished, after the cleanup of the test
class. If no test was running, it is disposed with the fixture.

These methods also have overloads that take an `ITestOutputHelper`. Those are [deprecated](MIGRATION.md#deprecated-apis).

If you create a fixture yourself, instead of letting xUnit.net do it, call `InitializeAsync()` if it needs that, and dispose
it. After that its methods throw an `ObjectDisposedException`.

## Logging

The fixture installs a logging provider that writes to the output of the test that is running when a message is logged. An
exception and its stack trace follow the message. An `OutputLoggerProvider` or `OutputLogger` that you construct yourself
writes to the output helper you give it.

In older versions, all logs went to the output of the first test (before 10.2), and exceptions were left out (before 11.1).

### Logger options

Override `ConfigureOutputLogger` to filter and format the messages:

```csharp
protected override void ConfigureOutputLogger(OutputLoggerOptions options)
{
    options.MinimumLevel = LogLevel.Warning;
    options.IncludeScopes = true;
    options.IncludeCategory = false;
    options.UseUtcTimestamp = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffK";
}
```

A line then looks like `Warning => order 42 => payment : declined :: 2026-12-31T09:30:00.000Z`.

| Option | Default | Effect |
|--------|---------|--------|
| `MinimumLevel` | `Trace` | Messages below it are not written; `None` turns output off |
| `IncludeScopes` | `false` | Writes active `BeginScope` scopes, outermost first |
| `IncludeCategory` | `true` | Writes the logger's category name |
| `UseUtcTimestamp` | `false` | Uses UTC instead of local time |
| `TimestampFormat` | `null` | A `DateTime` format string, applied with the invariant culture. `null` uses the current culture's general format. An invalid string throws `ArgumentException` |

The logging filters of the container apply first, and their default minimum level is `Information`. To see `Debug` or
`Trace` messages, lower that level too:

```csharp
protected override ILoggingBuilder AddLoggingProvider(ILoggingBuilder loggingBuilder, ILoggerProvider loggerProvider)
    => base.AddLoggingProvider(loggingBuilder.SetMinimumLevel(LogLevel.Trace), loggerProvider);
```

See `OutputLoggerOptionsTests.cs`.

### Using another logging provider

Override `AddLoggingProvider(...)` and add your provider to the `loggingBuilder`. Call the base method to keep the logs in the
test output as well.

### Writing to the test output from a service

The fixture registers `ITestContextAccessor` of xUnit.net, so a service can write to the output of the running test without
logging. If you register one yourself, it is used instead.

```csharp
public class OutputWritingGateway(ITestContextAccessor testContextAccessor)
{
    public void Charge(string orderId)
        => testContextAccessor.Current.TestOutputHelper?.WriteLine($"charging {orderId}");
}
```

See `TestContextAccessorTests.cs`.

## Reacting to the test lifecycle

A fixture can implement the notification interfaces of xUnit.net v4, for example to do something before each test class.
[XUNIT_V4.md](XUNIT_V4.md#fixtures-can-hook-the-test-lifecycle) shows how, and which of them the fixture already uses.
