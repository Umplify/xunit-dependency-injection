# Fixtures for applications

This page describes the two fixtures that run an application for your tests. They were added in 11.2.0.

- [Generic host](#generic-host): `TestBedHostFixture`
- [ASP.NET Core](#aspnet-core): `TestBedWebApplicationFixture<TProgram>`

## Generic host

`TestBedHostFixture` builds an `IHost` with the defaults of `Host.CreateApplicationBuilder`. The README shows
[how to derive from it](README.md#testing-an-application-built-on-the-generic-host), and Examples.md has
[a worked example](Examples.md#generic-host).

Everything that takes a `TestBedFixture` takes this fixture too: `TestBed<TFixture>`, `TestBedWithDI<TFixture>` with
`[Inject]`, [constructor injection](README.md#constructor-injection-into-test-classes-preview) and
[`[ServiceData]`](README.md#theory-data-from-services). `Host` returns the `IHost`.

**Order.** `InitializeAsyncCore()` runs first, then the host is built and its hosted services start, all before the first
test. On disposal the hosted services stop first, then `DisposeAsyncCore()` runs, then the container is disposed. To use
services before the first test, for example to seed a database, override `InitializeAsync()` and call the base method
first. If a hosted service fails to start, the tests fail with its exception, and what has started is stopped. If one
fails to stop, or a `BackgroundService` has failed in the meantime, xUnit.net reports that after the tests. A hosted
service has `HostOptions.ShutdownTimeout` (30 seconds by default) to stop. If it ignores that, disposal continues
5 seconds later with a `TimeoutException`.

**Environment.** It is `Development` unless you override `EnvironmentName`. In `Development` the host checks all
registrations when it builds the container, and does not resolve scoped services from the root container. Override
`GetServiceProviderOptions()` to change what is checked.

**Scopes.** As in other fixtures, [each test has its own scope](README.md#a-scope-for-each-test) for `[Inject]` properties and the
`GetService<T>()` of `TestBedWithDI`. Methods called on the fixture itself, such as `_fixture.GetService<T>()`, use the
root container, which refuses scoped services in `Development`. Use `_fixture.GetScopedService<T>()` for those. If you
turn `UsePerTestScope` off, the host still validates scopes, unless `GetServiceProviderOptions()` returns other options.

**Configuration.** Each of these overrides the ones before it:

1. Sources added to `ConfigurationBuilder`, then environment variables that start with `DOTNET_`
2. `appsettings.json`, then `appsettings.{Environment}.json`, both optional and next to the test assembly
3. Further files from `GetTestAppSettings()`
4. What `AddUserSecrets(...)` adds
5. Environment variables
6. Sources that `ConfigureHost(...)` adds to `builder.Configuration`

**Differences from the application.** They keep a test independent of the machine it runs on:

- `DOTNET_ENVIRONMENT`, `DOTNET_CONTENTROOT` and `DOTNET_APPLICATIONNAME` have no effect. To follow the machine, return
  `Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? base.EnvironmentName` from `EnvironmentName`.
- User secrets are not loaded unless you override `AddUserSecrets`.
- Logs go to the output of the running test only, not to the console, the debugger or the Windows event log. A
  background loop of a hosted service belongs to no test, so its logs are not shown. Add a provider in `ConfigureHost`
  if you need them.
- The host does not handle Ctrl+C, so it still stops the test run.
- Configuration files are not reloaded when they change.

**Limits.** `UseStandardConfigurationPrecedence` is always `true` and cannot be overridden. The container must be the
default one: if `ConfigureHost` plugs in another, such as Autofac, the initialization fails with a message that says so.

## ASP.NET Core

`TestBedWebApplicationFixture<TProgram>` runs an ASP.NET Core application in memory, with
`WebApplicationFactory<TProgram>`. The README shows [how to derive from it](README.md#testing-an-aspnet-core-application), and
Examples.md has [a worked example](Examples.md#aspnet-core-application). It can be used like
[`TestBedHostFixture`](#generic-host).

**Package.** `Xunit.Microsoft.DependencyInjection.AspNetCore` brings the main package along, and needs exactly the same version
of it. If your project references both, update them together: other combinations fail when you restore or build.

| Member | Purpose |
| ------ | ------- |
| `CreateClient(options)` | An `HttpClient` for the application. It is disposed with the fixture |
| `Server` | The `TestServer`, for example for `CreateHandler()` with SignalR or gRPC, or `CreateWebSocketClient()` |
| `EnvironmentName` | Override to change the environment. Default: `Development` |
| `ConfigureWebHost(builder)` | Override for everything else that `IWebHostBuilder` can configure, such as `UseSetting` |

**Referring to `Program`.** From .NET 10 on, the SDK makes the `Program` class of an application with top-level statements
public, so there is nothing to do. If your application declares an internal `Program` class itself, choose one of these:

- Make the class public. With top-level statements, that is `public partial class Program;` at the end of `Program.cs`.
- Use any public class of the application instead of `Program`. It only tells which assembly to run.
- Add `<InternalsVisibleTo Include="MyApp.Tests" />` to the project of the application. The fixture must then be internal
  too, so a public test class cannot take it in its constructor. It can declare `IClassFixture<MyWebAppFixture>` and call
  `await TestContext.Current.GetFixture<MyWebAppFixture>()`, or use
  [constructor injection](README.md#constructor-injection-into-test-classes-preview).

**Order.** `InitializeAsyncCore()` runs first, then the application starts with its hosted services. Its own
registrations come first, then those in `ConfigureWebHost`, then `AddServices`. On disposal, the clients are disposed and
the application stops first, then `DisposeAsyncCore()` runs, then the container is disposed. If the application does not
start, the tests fail with the exception of its `Program`, and what has started is released.

**Configuration.** The application keeps its own. The sources of the fixture (`ConfigurationBuilder`, then
`GetTestAppSettings()`, then `AddUserSecrets(...)`) come right before the environment variables. They override the default
files, such as `appsettings.json`, but not what `Program.cs` adds to its configuration itself. Sources that
`ConfigureWebHost` adds with `ConfigureAppConfiguration` override everything. All of them are added when the
application builds its host. For a value that `Program.cs` reads before that, such as
`builder.Configuration["ConnectionString"]`, call `builder.UseSetting("ConnectionString", "...")` in `ConfigureWebHost`.

**Logs.** They go to the output of the test that sent the request, also when tests run in parallel. What a background loop
or a timer of the application logs belongs to no test, or to the test whose request started it.

**Scopes.** As in other fixtures, [each test has its own scope](README.md#a-scope-for-each-test). It is not the one of a request:
each request has its own, as always. The application decides whether scopes are validated, which it does in `Development`.
That applies also if you turn `UsePerTestScope` off, unless `GetServiceProviderOptions()` returns other options.

**Differences from `TestBedHostFixture`:**

- The configuration files are those of the application, in its project folder, and not those next to the test assembly.
- The user secrets of the application are loaded in `Development`, because the application does that itself. To keep them
  out, use another environment, such as `Testing`.
- Of the logging providers that the application registers, those for the console, the debugger, event tracing and the
  Windows event log are removed, and others stay. To get one of the four back, add it in `ConfigureWebHost`.
- `GetServiceProviderOptions()` is called before the application has a configuration, so do not use `Configuration` there.

Variables such as `ASPNETCORE_ENVIRONMENT`, `ASPNETCORE_CONTENTROOT` and their `DOTNET_` variants have no effect here
either.

**Limits.**

- The application must pass its arguments on, as in `WebApplication.CreateBuilder(args)`. Otherwise it does not know the
  environment of the fixture, and the initialization fails with a message that says so.
- The `Program` and the fixture both stop the host, as with `WebApplicationFactory` alone, so `StopAsync` of a hosted
  service can be called twice.
- The container must be the default one, and a logging library that replaces `ILoggerFactory`, such as Serilog with
  `UseSerilog()`, does not write to the test output.
- If the application registers an `IHostLifetime` of its own, its `Program` disposes the container as soon as the
  application stops. `DisposeAsyncCore()` cannot use services then.
- Hosted services cannot call `CreateClient()` while they start. The initialization fails with a message that says so.
- The application always runs on `TestServer`. Kestrel, which browser tests need, is not supported.
- Applications with a `CreateWebHostBuilder` method are not supported. `CreateHostBuilder` is.
- There is no `WithWebHostBuilder`, which would start a second application that the fixture does not know. Derive another
  fixture for another configuration.
