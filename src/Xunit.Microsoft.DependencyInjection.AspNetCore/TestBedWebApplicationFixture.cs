using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Hosting;
using Xunit.Microsoft.DependencyInjection.Logging;

namespace Xunit.Microsoft.DependencyInjection.AspNetCore;

/// <summary>
/// A fixture that runs an ASP.NET Core application in memory, with <see cref="WebApplicationFactory{TEntryPoint}"/>.
/// Tests send requests to it with <see cref="CreateClient"/>, and get services from the container of the application. Use
/// it wherever a <see cref="TestBedFixture"/> can be used.
/// </summary>
/// <remarks>
/// <para>
/// xUnit.net initializes the fixture before the first test: <see cref="TestBedFixture.InitializeAsyncCore"/> runs, then
/// the application starts, with its hosted services. When the fixture is disposed, the clients are disposed and the
/// application stops first, then <see cref="TestBedFixture.DisposeAsyncCore"/> runs, and then the remaining test scopes
/// and the container are disposed.
/// </para>
/// <para>
/// The application keeps its own configuration, including its user secrets in <c>Development</c>. What the fixture adds
/// comes right before the environment variables, so it overrides the default files, such as <c>appsettings.json</c>, but
/// not what the <c>Program</c> adds after its defaults:
/// <see cref="TestBedFixture.ConfigurationBuilder"/>, the files of <see cref="TestBedFixture.GetTestAppSettings"/>, which
/// are searched for next to the test assembly, and <see cref="TestBedFixture.AddUserSecrets"/>.
/// </para>
/// <para>
/// All of this is added when the application builds its host. What its <c>Program</c> reads from the configuration before
/// that can only be replaced by <c>UseSetting</c> in <see cref="ConfigureWebHost"/>.
/// </para>
/// <para>
/// Logs go to the output of the test that sent the request, and not to the console, the debugger or the event log.
/// Ctrl+C is left to the test runner.
/// </para>
/// </remarks>
/// <typeparam name="TProgram">
/// The <c>Program</c> class of the application, or any other class of its assembly.
/// </typeparam>
public abstract class TestBedWebApplicationFixture<TProgram> : TestBedFixture
	where TProgram : class
{
	// The factory keeps its clients in a list that is not safe to use in parallel.
	private readonly Lock _clientsLock = new();
	private bool _acceptsClients;
	private ApplicationLifetime? _lifetime;
	private Factory? _factory;
	private IHost? _host;
	private Exception? _configurationFailure;
	private bool _applicationIsReleased;
	private volatile bool _isReleasing;

	/// <summary>
	/// Initializes the fixture. The application starts later, in <see cref="InitializeAsync"/>.
	/// </summary>
	protected TestBedWebApplicationFixture()
		=> ConfigurationBuilder.SetBasePath(AppContext.BaseDirectory);

	/// <summary>
	/// The server in memory. Use it to connect without an <see cref="HttpClient"/>, for example with
	/// <see cref="TestServer.CreateHandler()"/> for SignalR and gRPC, or <see cref="TestServer.CreateWebSocketClient"/>.
	/// </summary>
	/// <exception cref="InvalidOperationException">The fixture has not been initialized.</exception>
	/// <exception cref="ObjectDisposedException">The fixture has been disposed.</exception>
	public TestServer Server => (TestServer)GetServiceProvider().GetRequiredService<IServer>();

	/// <summary>
	/// The environment of the application. Defaults to <c>Development</c>, whatever <c>ASPNETCORE_ENVIRONMENT</c> says.
	/// </summary>
	/// <remarks>
	/// Read once, after <see cref="TestBedFixture.InitializeAsyncCore"/>. The application receives it in the arguments of
	/// its <c>Program</c>. If it does not use them, and runs in another environment, the initialization fails.
	/// </remarks>
	protected virtual string EnvironmentName => Environments.Development;

	/// <summary>
	/// Always <see langword="true"/>, because an application uses the standard order. It cannot be overridden.
	/// </summary>
	protected sealed override bool UseStandardConfigurationPrecedence => true;

	/// <summary>
	/// Whether each test gets its own service scope. Defaults to <see langword="true"/> here, as in a
	/// <see cref="TestBedHostFixture"/>, because an application does not resolve scoped services from its root container
	/// in <c>Development</c>.
	/// </summary>
	/// <remarks>
	/// <see cref="TestBedFixture.UsePerTestScope"/> describes the scope. A request has a scope of its own.
	/// Preview: this may change in any 11.x release.
	/// </remarks>
	protected override bool UsePerTestScope => true;

	/// <summary>
	/// Creates a client for the application, which is disposed with the fixture. Safe to call from parallel tests.
	/// </summary>
	/// <param name="options">
	/// The base address, and whether the client follows redirects and handles cookies, which it does by default.
	/// </param>
	/// <exception cref="InvalidOperationException">
	/// The fixture has not been initialized, or the application is still starting, for example in a hosted service.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The fixture has been disposed, or is being disposed.</exception>
	public HttpClient CreateClient(WebApplicationFactoryClientOptions? options = null)
	{
		GetServiceProvider();
		lock (_clientsLock)
		{
			if (_acceptsClients && _factory is { } factory)
			{
				return factory.CreateClient(options ?? factory.ClientOptions);
			}
		}
		ObjectDisposedException.ThrowIf(_isReleasing, this);
		// The factory does not know the running application yet, and would start a second one.
		throw new InvalidOperationException(
			$"The application of {GetType().Name} has not started yet. Create clients after {nameof(InitializeAsync)}, and not in hosted services that are starting.");
	}

	/// <summary>
	/// Override to configure the application, for example to set values that its <c>Program</c> reads with
	/// <c>UseSetting</c>, or to add configuration sources that override all others with <c>ConfigureAppConfiguration</c>.
	/// The default does nothing.
	/// </summary>
	/// <remarks>
	/// Called once, before the <c>Program</c> of the application runs. The container must stay the default one of
	/// Microsoft.Extensions.DependencyInjection. With another one, the initialization of the fixture fails.
	/// </remarks>
	/// <param name="builder">The builder of the web host.</param>
	protected virtual void ConfigureWebHost(IWebHostBuilder builder) { }

	/// <summary>
	/// Override to replace services of the application, for example with fakes, or to add services for the tests.
	/// The default does nothing.
	/// </summary>
	/// <remarks>
	/// Called once, after the application and <see cref="ConfigureWebHost"/> have registered their services, so that the
	/// last registration of a service is the one made here.
	/// </remarks>
	/// <param name="services">The services of the application.</param>
	/// <param name="configuration">The configuration of the application.</param>
	protected override void AddServices(IServiceCollection services, IConfiguration configuration) { }

	/// <summary>
	/// Called by xUnit.net before the first test that uses the fixture. Runs
	/// <see cref="TestBedFixture.InitializeAsyncCore"/>, then starts the application.
	/// </summary>
	/// <remarks>
	/// To use services before the first test, for example to seed a database, override this method and call the base
	/// method first. If you create the fixture yourself, call this method before you use the fixture. If the
	/// <c>Program</c> of the application fails, its exception is thrown, whatever its type.
	/// </remarks>
	/// <exception cref="InvalidOperationException">
	/// The fixture has been initialized already, or the application has not started.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The fixture has been disposed.</exception>
	public override async ValueTask InitializeAsync()
	{
		ObjectDisposedException.ThrowIf(_applicationIsReleased, this);
		if (_factory is not null)
		{
			throw new InvalidOperationException($"{GetType().Name} has been initialized already.");
		}
		await base.InitializeAsync();
		try
		{
			_lifetime = new ApplicationLifetime();
			_factory = new Factory(this);
			// Not on this thread, because it blocks until the application has started.
			await Task.Run(() =>
			{
				ApplicationLifetime.IsInApplication = true;
				_factory.StartServer();
			});
			lock (_clientsLock)
			{
				_acceptsClients = true;
			}
		}
		catch (Exception exception)
		{
			try
			{
				await Cleanup.RunAllAsync([StopAsync, DisposeServiceProviderAsync]);
			}
			catch
			{
				// What has never started can fail to stop. That would only hide the reason for all this.
			}
			if (_configurationFailure is not null && _configurationFailure != exception)
			{
				// The application has caught it, so all that is known otherwise is that it did not start.
				throw new InvalidOperationException($"{GetType().Name} could not configure the application. {_configurationFailure.Message}", _configurationFailure);
			}
			throw;
		}
	}

	internal override ServiceProvider BuildServiceProvider(ITestOutputHelper testOutputHelper)
		=> _host switch
		{
			null when _applicationIsReleased => throw new ObjectDisposedException(GetType().FullName),
			null => throw new InvalidOperationException(
				$"The application of {GetType().Name} is not running. {nameof(InitializeAsync)} starts it, after " +
				$"{nameof(InitializeAsyncCore)}. xUnit.net calls that method for the fixtures it creates; for others, call it yourself. " +
				"An override of it must call the base method."),
			{ Services: ServiceProvider serviceProvider } => serviceProvider,
			{ Services: var services } => throw new InvalidOperationException(
				$"{GetType().Name} cannot use the container {services.GetType()}. The application must use the default container of " +
				"Microsoft.Extensions.DependencyInjection."),
		};

	internal override ValueTask StopAsync()
	{
		_isReleasing = true;
		lock (_clientsLock)
		{
			_acceptsClients = false;
		}
		return Cleanup.RunAllAsync(
			[
				// The clients and the server. The factory does not get hold of the host.
				() => _factory?.DisposeAsync() ?? default,
				() => _host is null ? default : TestHost.StopAsync(_host, GetType(), stopsItself: true),
			]);
	}

	// Not on this thread, which may be the only one of a synchronization context that the steps would return to.
	internal override void Stop() => Task.Run(() => StopAsync().AsTask()).GetAwaiter().GetResult();

	internal override async ValueTask DisposeServiceProviderAsync()
	{
		var host = ReleaseHost();
		try
		{
			// The host disposes the container too, which has no effect the second time.
			await Cleanup.RunAllAsync([() => DisposeAsync(host), base.DisposeServiceProviderAsync]);
		}
		finally
		{
			_lifetime?.LetProgramEnd();
		}

		static ValueTask DisposeAsync(IHost? host)
		{
			if (host is IAsyncDisposable asyncDisposable)
			{
				return asyncDisposable.DisposeAsync();
			}
			host?.Dispose();
			return default;
		}
	}

	internal override void DisposeServiceProvider()
	{
		var host = ReleaseHost();
		try
		{
			// On another thread for the same reason as in Stop.
			Task.Run(() => Cleanup.RunAll([() => host?.Dispose(), base.DisposeServiceProvider])).GetAwaiter().GetResult();
		}
		finally
		{
			_lifetime?.LetProgramEnd();
		}
	}

	private IHost? ReleaseHost()
	{
		var host = _host;
		_host = null;
		_factory = null;
		_applicationIsReleased = true;
		return host;
	}

	/// <summary>Configures the application. Called by the factory before it runs the entry point.</summary>
	private void Configure(IWebHostBuilder builder)
	{
		// The factory passes these settings to the entry point as arguments.
		builder.UseEnvironment(EnvironmentName ?? throw new InvalidOperationException($"{GetType().Name}.{nameof(EnvironmentName)} is null."));
		// Watching files is of no use to tests, and many fixtures doing it can exceed the limits of the system.
		builder.UseSetting("hostBuilder:reloadConfigOnChange", "false");
		builder.ConfigureServices((_, services) => TestHost.Isolate(services, _lifetime));
		builder.ConfigureAppConfiguration((_, configuration) => KeepFailure(() => AddFixtureSources(configuration)));

		ConfigureWebHost(builder);

		var environmentName = builder.GetSetting(WebHostDefaults.EnvironmentKey);
		builder.ConfigureServices((context, services) => KeepFailure(() =>
		{
			if (!context.HostingEnvironment.IsEnvironment(environmentName!))
			{
				throw new InvalidOperationException(
					$"The application runs in the environment {context.HostingEnvironment.EnvironmentName}, but {GetType().Name} asks for " +
					$"{environmentName}. Pass the arguments of the application on, as in WebApplication.CreateBuilder(args), or override " +
					$"{nameof(EnvironmentName)} if the application always runs in the same environment.");
			}
			Configuration = (IConfigurationRoot)context.Configuration;
			AddFixtureServices(services, context.Configuration, TestContext.Current.TestOutputHelper ?? NullTestOutputHelper.Instance);
		}));
	}

	/// <summary>Remembers an exception that passes through the application, which may catch it.</summary>
	private void KeepFailure(Action configure)
	{
		try
		{
			configure();
		}
		catch (Exception exception)
		{
			_configurationFailure = exception;
			throw;
		}
	}

	/// <summary>
	/// Puts the sources that the members of <see cref="TestBedFixture"/> supply right before the environment variables.
	/// </summary>
	private void AddFixtureSources(IConfigurationBuilder configuration)
	{
		var sources = configuration.Sources;
		var variables = sources.OfType<EnvironmentVariablesConfigurationSource>().LastOrDefault(source => string.IsNullOrEmpty(source.Prefix));
		var next = variables is null ? sources.Count : sources.IndexOf(variables);
		foreach (var source in ConfigurationBuilder.Sources)
		{
			sources.Insert(next++, FixtureSources.WithDefaultsOf(ConfigurationBuilder, source));
		}
		foreach (Action<IConfigurationBuilder> add in (Action<IConfigurationBuilder>[])[AddTestAppSettings, AddUserSecrets])
		{
			var earlier = sources.Take(next).Select(source => FixtureSources.WithDefaultsOf(configuration, source));
			foreach (var source in FixtureSources.Collect(add, ConfigurationBuilder.GetFileProvider(), earlier))
			{
				sources.Insert(next++, source);
			}
		}
	}

	/// <summary>Runs the application until it has started.</summary>
	private IHost StartHost(IHostBuilder builder, ApplicationLifetime lifetime)
	{
		try
		{
			// Without options, the application decides, which depends on the environment.
			if (GetServiceProviderOptions() is { } serviceProviderOptions)
			{
				builder.UseServiceProviderFactory(new DefaultServiceProviderFactory(serviceProviderOptions));
			}
			_host = builder.Build();
			// Before the start, so that hosted services can already use the fixture.
			GetServiceProvider();
			var applicationStarted = _host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStarted;
			var started = _host.StartAsync(TestContext.Current.CancellationToken);
			lifetime.LetProgramStart(applicationStarted);
			started.GetAwaiter().GetResult();
			if (!applicationStarted.IsCancellationRequested)
			{
				throw new InvalidOperationException(
					$"The Program of {typeof(TProgram).Assembly.GetName().Name} has ended before the application started. If it catches exceptions, " +
					"let it rethrow them to see the reason here.");
			}
			return new HostOfFixture(_host);
		}
		catch
		{
			lifetime.CancelProgram();
			throw;
		}
	}

	private sealed class Factory(TestBedWebApplicationFixture<TProgram> fixture) : WebApplicationFactory<TProgram>
	{
		private readonly ApplicationLifetime _lifetime = fixture._lifetime!;

		protected override void ConfigureWebHost(IWebHostBuilder builder) => fixture.Configure(builder);

		protected override IHost CreateHost(IHostBuilder builder) => fixture.StartHost(builder, _lifetime);

		protected override IWebHostBuilder? CreateWebHostBuilder()
			=> base.CreateWebHostBuilder() is null
				? null
				: throw new NotSupportedException(
					$"{fixture.GetType().Name} cannot run an application with a CreateWebHostBuilder method. Use WebApplication.CreateBuilder or a CreateHostBuilder method.");

		protected override TestServer CreateServer(IServiceProvider serviceProvider)
		{
			// The application asks for the server while it builds the host, right after the factory has got hold of the host.
			_lifetime.WaitUntilProgramMayStart();
			var server = base.CreateServer(serviceProvider);
			// With it, a request belongs to the test that sends it: TestContext.Current, which the logger uses, is the same.
			server.PreserveExecutionContext = true;
			return server;
		}
	}

	/// <summary>
	/// Keeps the factory from stopping and disposing the host, which it does after disposing the clients. The fixture does
	/// that later, and asynchronously.
	/// </summary>
	private sealed class HostOfFixture(IHost host) : IHost
	{
		public IServiceProvider Services => host.Services;

		public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

		public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

		public void Dispose() { }
	}
}
