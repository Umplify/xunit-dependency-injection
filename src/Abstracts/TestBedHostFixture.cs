using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.Hosting;
using System.Reflection;

namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// A fixture whose container, configuration and hosted services come from an <see cref="IHost"/>, built with the
/// defaults of <c>Host.CreateApplicationBuilder</c> as an application does. Use it wherever a
/// <see cref="TestBedFixture"/> can be used.
/// </summary>
/// <remarks>
/// <para>
/// xUnit.net initializes the fixture before the first test: <see cref="TestBedFixture.InitializeAsyncCore"/> runs, then
/// the host is built and its hosted services start. When the fixture is disposed, the hosted services stop first, then
/// <see cref="TestBedFixture.DisposeAsyncCore"/> runs, and then the remaining test scopes and the container are disposed.
/// </para>
/// <para>
/// Later sources override earlier ones: <see cref="TestBedFixture.ConfigurationBuilder"/>, environment variables that
/// start with <c>DOTNET_</c>, <c>appsettings.json</c>, <c>appsettings.{Environment}.json</c>, the files of
/// <see cref="TestBedFixture.GetTestAppSettings"/>, <see cref="TestBedFixture.AddUserSecrets"/>, all environment
/// variables, and what <see cref="ConfigureHost"/> adds. A file of <see cref="TestBedFixture.GetTestAppSettings"/> that
/// the host loads anyway keeps its place. Files are searched for next to the test assembly.
/// </para>
/// <para>
/// So that tests behave the same on every machine, some defaults of the host differ. Variables such as
/// <c>DOTNET_ENVIRONMENT</c> do not change the environment, content root or application name, and user secrets are loaded
/// only by an <see cref="TestBedFixture.AddUserSecrets"/> override. Logs go to the test output only, Ctrl+C is left to
/// the test runner, and configuration files are not watched for changes.
/// </para>
/// <para>
/// In the default environment, <c>Development</c>, the container validates its registrations when it is built, and scoped
/// services cannot be resolved from the root container. So that they work in <see cref="InjectAttribute"/> properties,
/// <see cref="UsePerTestScope"/> is on. To change the validation, override
/// <see cref="TestBedFixture.GetServiceProviderOptions"/>.
/// </para>
/// </remarks>
public abstract class TestBedHostFixture : TestBedFixture
{
	private IHost? _host;
	private bool _hostIsReleased;

	/// <summary>
	/// Initializes the fixture. The host is built later, by <see cref="InitializeAsync"/>.
	/// </summary>
	protected TestBedHostFixture()
		=> ConfigurationBuilder.SetBasePath(AppContext.BaseDirectory);

	/// <summary>
	/// The host, which is available from the moment its hosted services start until the fixture is disposed.
	/// </summary>
	/// <exception cref="InvalidOperationException">The fixture has not been initialized.</exception>
	/// <exception cref="ObjectDisposedException">The fixture has been disposed.</exception>
	public IHost Host
	{
		get
		{
			GetServiceProvider();
			return _host ?? throw new ObjectDisposedException(GetType().FullName);
		}
	}

	/// <summary>
	/// The environment of the host. Defaults to <c>Development</c>, whatever <c>DOTNET_ENVIRONMENT</c> says.
	/// </summary>
	/// <remarks>Read once, after <see cref="TestBedFixture.InitializeAsyncCore"/>.</remarks>
	protected virtual string EnvironmentName => Environments.Development;

	/// <summary>
	/// Always <see langword="true"/>, because a host uses the standard order. It cannot be overridden.
	/// </summary>
	protected sealed override bool UseStandardConfigurationPrecedence => true;

	/// <summary>
	/// Whether each test gets its own service scope. Defaults to <see langword="true"/> here, unlike in other fixtures,
	/// because the host does not resolve scoped services from its root container in <c>Development</c>.
	/// </summary>
	/// <remarks>
	/// <see cref="TestBedFixture.UsePerTestScope"/> describes the scope. Preview: this may change in any 11.x release.
	/// </remarks>
	protected override bool UsePerTestScope => true;

	/// <summary>
	/// Override to configure the host as the application does, for example with its extension methods for
	/// <see cref="IHostApplicationBuilder"/>, or to add configuration sources that override all others.
	/// The default does nothing.
	/// </summary>
	/// <remarks>
	/// Called once, before <see cref="TestBedFixture.AddServices"/>, whose registrations therefore replace those made here.
	/// The container must stay the default one of Microsoft.Extensions.DependencyInjection. With another
	/// <see cref="IServiceProviderFactory{TContainerBuilder}"/>, the initialization of the fixture fails.
	/// </remarks>
	/// <param name="builder">The builder of the host, with its configuration loaded.</param>
	protected virtual void ConfigureHost(IHostApplicationBuilder builder) { }

	/// <summary>
	/// Called by xUnit.net before the first test that uses the fixture. Runs
	/// <see cref="TestBedFixture.InitializeAsyncCore"/>, then builds the host and starts its hosted services.
	/// </summary>
	/// <remarks>
	/// To use services before the first test, for example to seed a database, override this method and call the base
	/// method first. If you create the fixture yourself, call this method before you use the fixture.
	/// </remarks>
	/// <exception cref="InvalidOperationException">
	/// The fixture has been initialized already, or <see cref="ConfigureHost"/> has replaced the container.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The fixture has been disposed.</exception>
	public override async ValueTask InitializeAsync()
	{
		ObjectDisposedException.ThrowIf(_hostIsReleased, this);
		if (_host is not null)
		{
			throw new InvalidOperationException($"{GetType().Name} has been initialized already.");
		}
		await base.InitializeAsync();
		try
		{
			_host = BuildHost();
			// Before the start, so that hosted services can already use the fixture.
			GetServiceProvider();
			await _host.StartAsync(TestContext.Current.CancellationToken);
		}
		catch
		{
			try
			{
				await Cleanup.RunAllAsync([StopAsync, DisposeServiceProviderAsync]);
			}
			catch
			{
				// Services that have never started can fail to stop. That would only hide the reason for all this.
			}
			throw;
		}
	}

	internal override ServiceProvider BuildServiceProvider(ITestOutputHelper testOutputHelper)
		=> _host switch
		{
			null when _hostIsReleased => throw new ObjectDisposedException(GetType().FullName),
			null => throw new InvalidOperationException(
				$"The host of {GetType().Name} is not running. {nameof(InitializeAsync)} builds and starts it, after " +
				$"{nameof(InitializeAsyncCore)}. xUnit.net calls that method for the fixtures it creates; for others, call it yourself. " +
				"An override of it must call the base method."),
			{ Services: ServiceProvider serviceProvider } => serviceProvider,
			{ Services: var services } => throw new InvalidOperationException(
				$"{GetType().Name} cannot use the container {services.GetType()}. {nameof(ConfigureHost)} must keep the default " +
				"container of Microsoft.Extensions.DependencyInjection."),
		};

	internal override ValueTask StopAsync()
		=> _host is null ? default : TestHost.StopAsync(_host, GetType());

	// Not on this thread, which may be the only one of a synchronization context that the steps would return to.
	internal override void Stop() => Task.Run(() => StopAsync().AsTask()).GetAwaiter().GetResult();

	internal override async ValueTask DisposeServiceProviderAsync()
	{
		var host = ReleaseHost();
		// The host disposes the container too, which has no effect the second time.
		await Cleanup.RunAllAsync([() => DisposeAsync(host), base.DisposeServiceProviderAsync]);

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
		Cleanup.RunAll([() => host?.Dispose(), base.DisposeServiceProvider]);
	}

	private IHost? ReleaseHost()
	{
		var host = _host;
		_host = null;
		_hostIsReleased = true;
		return host;
	}

	private IHost BuildHost()
	{
		var configuration = new ConfigurationManager();
		// Watching files is of no use to tests, and many fixtures doing it can exceed the limits of the system.
		configuration.AddInMemoryCollection([new("hostBuilder:reloadConfigOnChange", "false")]);
		try
		{
			// All names are given, because the host would otherwise take them from environment variables.
			var builder = new HostApplicationBuilder(new HostApplicationBuilderSettings
			{
				ApplicationName = (Assembly.GetEntryAssembly() ?? GetType().Assembly).GetName().Name,
				Configuration = configuration,
				ContentRootPath = AppContext.BaseDirectory,
				EnvironmentName = EnvironmentName ?? throw new InvalidOperationException($"{GetType().Name}.{nameof(EnvironmentName)} is null."),
			});
			TestHost.Isolate(builder.Services);
			AddFixtureSources(configuration);
			Configuration = configuration;

			// Without options, the host decides, which depends on the environment.
			if (GetServiceProviderOptions() is { } serviceProviderOptions)
			{
				builder.ConfigureContainer(new DefaultServiceProviderFactory(serviceProviderOptions));
			}
			ConfigureHost(builder);
			AddFixtureServices(builder.Services, configuration, TestContext.Current.TestOutputHelper ?? NullTestOutputHelper.Instance);
			return builder.Build();
		}
		catch
		{
			configuration.Dispose();
			throw;
		}
	}

	/// <summary>
	/// Puts the sources that the members of <see cref="TestBedFixture"/> supply into their place among the default ones.
	/// </summary>
	private void AddFixtureSources(ConfigurationManager configuration)
	{
		var sources = configuration.Sources;
		// The host loads the secrets of the test project in Development, if this machine has any.
		foreach (var secrets in sources.Where(source => source is JsonConfigurationSource { Path: "secrets.json" }).ToArray())
		{
			sources.Remove(secrets);
		}

		foreach (var source in ConfigurationBuilder.Sources.Reverse())
		{
			sources.Insert(0, WithDefaultsOf(ConfigurationBuilder, source));
		}

		// The last default source: the variables without a prefix.
		var next = sources.IndexOf(sources.OfType<EnvironmentVariablesConfigurationSource>().Last());
		foreach (var file in Collect(AddTestAppSettings).Cast<JsonConfigurationSource>())
		{
			var loaded = sources.Take(next).OfType<JsonConfigurationSource>().FirstOrDefault(source => IsSameFile(source, file));
			if (loaded is null)
			{
				sources.Insert(next++, file);
			}
			else
			{
				// Behind the file for the environment, appsettings.json would override it. Replaced, because it may now be required.
				sources[sources.IndexOf(loaded)] = file;
			}
		}
		foreach (var source in Collect(AddUserSecrets))
		{
			sources.Insert(next++, source);
		}

		List<IConfigurationSource> Collect(Action<IConfigurationBuilder> add)
		{
			var builder = new ConfigurationBuilder().SetFileProvider(configuration.GetFileProvider());
			// An override can read the settings so far, for example to find out where the secrets are.
			IConfigurationSource[] earlier = [.. sources.Take(next)];
			foreach (var source in earlier)
			{
				builder.Add(source);
			}
			add(builder);
			return [.. builder.Sources.Except(earlier).Select(source => WithDefaultsOf(builder, source))];
		}
	}

	/// <summary>Lets a source for a file keep the base path of the builder it was added to.</summary>
	private static IConfigurationSource WithDefaultsOf(IConfigurationBuilder builder, IConfigurationSource source)
	{
		(source as FileConfigurationSource)?.EnsureDefaults(builder);
		return source;
	}

	private static bool IsSameFile(FileConfigurationSource one, FileConfigurationSource other)
		=> GetFullPath(one) is { } path && string.Equals(path, GetFullPath(other), StringComparison.OrdinalIgnoreCase);

	private static string? GetFullPath(FileConfigurationSource source)
		=> source.Path is null ? null : source.FileProvider?.GetFileInfo(source.Path).PhysicalPath;
}
