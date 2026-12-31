using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Diagnostics.CodeAnalysis;
using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// Base fixture abstraction that configures dependency injection, configuration sources
/// (JSON, user secrets, environment variables) and logging for test classes.
/// Derived fixtures register services via <see cref="AddServices"/> and configuration files
/// via <see cref="GetTestAppSettings"/>.
/// </summary>
/// <remarks>
/// The fixture implements <see cref="INotifyTestLifecycleAsync"/> to release the scopes of a test, those created by
/// <see cref="GetScopedService{T}()"/> and <see cref="UsePerTestScope"/>, when the test finishes.
/// A derived fixture that implements that interface itself replaces this. The scopes its test classes use are then
/// released by <see cref="TestBed{TFixture}.DisposeAsync"/>, before the derived fixture is told that the test finished.
/// If that method does not run, the scopes are released after the test case: when the test class has another base class,
/// replaces <c>DisposeAsync</c> without calling it, or fails in its constructor or <c>InitializeAsync</c>.
/// Implement <see cref="INotifyTestLifecycle"/> to observe tests without that effect.
/// <para>
/// For that, and for tests that report only the end of their test case, such as those of Xunit.StaFact, the fixture
/// implements <see cref="INotifyTestCaseLifecycleAsync"/>. If a derived fixture implements that interface itself, what is
/// left is released with the fixture, or still after the test case with <c>[assembly: EnableConstructorInjection]</c>.
/// Implement <see cref="INotifyTestCaseLifecycle"/> instead.
/// </para>
/// <para>
/// In the same way it implements <see cref="INotifyTestMethodLifecycleAsync"/> to release the scope behind the rows of
/// <see cref="ServiceDataAttribute"/> when all tests of the theory have finished. If a derived fixture implements that
/// interface itself, this scope is released with the fixture. Implement <see cref="INotifyTestMethodLifecycle"/> instead.
/// </para>
/// <para>
/// The container has xUnit.net's <see cref="ITestContextAccessor"/> registered, so application services can
/// reach the running test, for example to write to its output. A registration of your own takes its place.
/// </para>
/// </remarks>
public abstract class TestBedFixture : IDisposable, IAsyncDisposable, IAsyncLifetime, INotifyTestLifecycleAsync, INotifyTestCaseLifecycleAsync, INotifyTestMethodLifecycleAsync
{
	private readonly ServiceCollection _services;
	private readonly Lock _serviceProviderLock = new();
	private readonly TestScopeTracker _testScopes = new();
	private volatile ServiceProvider? _serviceProvider;
	private volatile bool _disposed;
	private bool? _usePerTestScope;
	private bool _disposedValue;
	private bool _disposedAsync;
	private bool _servicesAdded;

	/// <summary>
	/// Initializes the fixture, creating a service collection and configuration builder.
	/// </summary>
	protected TestBedFixture()
	{
		_services = new ServiceCollection();
		ConfigurationBuilder = new ConfigurationBuilder().SetBasePath(Directory.GetCurrentDirectory());
		_servicesAdded = false;
	}

	/// <summary>
	/// The combined configuration root composed of JSON files, user secrets (optional) and environment variables.
	/// </summary>
	public IConfigurationRoot? Configuration { get; internal set; }

	/// <summary>
	/// The configuration builder used to assemble the <see cref="Configuration"/>.
	/// </summary>
	public IConfigurationBuilder ConfigurationBuilder { get; private set; }

	/// <summary>
	/// Builds (lazily) and returns the root <see cref="ServiceProvider"/> including logging provider and options.
	/// Subsequent calls return a cached provider.
	/// </summary>
	/// <remarks>Deprecated: use <see cref="GetServiceProvider()"/>, which returns the same container.</remarks>
	/// <param name="testOutputHelper">
	/// Receives what is logged while no test is running, if this call builds the container. Otherwise it is not used.
	/// </param>
	/// <exception cref="ObjectDisposedException">The fixture has been disposed.</exception>
	[Obsolete(Deprecations.GetServiceProvider, DiagnosticId = Deprecations.DiagnosticId, UrlFormat = Deprecations.UrlFormat)]
	public ServiceProvider GetServiceProvider(ITestOutputHelper testOutputHelper)
		=> GetServiceProviderCore(testOutputHelper);

	/// <summary>Builds the container on the first call, and returns it.</summary>
	/// <param name="testOutputHelper">Where the loggers of the container write while no test is running.</param>
	internal ServiceProvider GetServiceProviderCore(ITestOutputHelper testOutputHelper)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		if (_serviceProvider is not null)
		{
			return _serviceProvider;
		}

		lock (_serviceProviderLock)
		{
			// Without this, a caller that was waiting while the fixture was disposed would build a new, empty container.
			ObjectDisposedException.ThrowIf(_disposed, this);
			if (_serviceProvider is not null)
			{
				return _serviceProvider;
			}
			return _serviceProvider = BuildServiceProvider(testOutputHelper);
		}
	}

	/// <summary>
	/// Creates the container. Called under a lock, until it succeeds once.
	/// </summary>
	internal virtual ServiceProvider BuildServiceProvider(ITestOutputHelper testOutputHelper)
	{
		if (!_servicesAdded)
		{
			Configuration = GetConfigurationRoot();
			AddFixtureServices(_services, Configuration, testOutputHelper);
			_servicesAdded = true;
		}
		var serviceProviderOptions = GetServiceProviderOptions();
		return serviceProviderOptions is null
			? _services.BuildServiceProvider()
			: _services.BuildServiceProvider(serviceProviderOptions);
	}

	/// <summary>
	/// Adds the services of the derived fixture and those that every fixture provides. Called once, when
	/// <see cref="Configuration"/> is available.
	/// </summary>
	internal void AddFixtureServices(IServiceCollection services, IConfiguration configuration, ITestOutputHelper testOutputHelper)
	{
		// Before AddServices, so that invalid options fail without leaving services registered twice.
		var outputLoggerOptions = new OutputLoggerOptions();
		ConfigureOutputLogger(outputLoggerOptions);
		AddServices(services, configuration);
		services.AddLogging(loggingBuilder => AddLoggingProvider(loggingBuilder, new OutputLoggerProvider(testOutputHelper, followCurrentTest: true, outputLoggerOptions)));
		services.AddOptions();
		// Last, so that a registration made by the fixture wins.
		services.TryAddSingleton<ITestContextAccessor>(TestContextAccessor.Instance);
		_usePerTestScope = UsePerTestScope;
	}

	private static ITestOutputHelper CurrentTestOutputHelper
		=> TestContext.Current.TestOutputHelper ?? NullTestOutputHelper.Instance;

	/// <summary>
	/// Builds (lazily) and returns the root <see cref="ServiceProvider"/> including logging provider and options.
	/// Subsequent calls return a cached provider.
	/// Loggers created by the container write to the output of whichever test is running when they log.
	/// </summary>
	/// <remarks>
	/// Initialization is thread-safe, so a fixture shared by tests that run concurrently
	/// (for example under xUnit.net v4's <c>ParallelMode.All</c>) still builds exactly one container.
	/// </remarks>
	/// <exception cref="ObjectDisposedException">The fixture has been disposed.</exception>
	public ServiceProvider GetServiceProvider()
		=> GetServiceProviderCore(CurrentTestOutputHelper);

	/// <summary>
	/// Resolves a service of type <typeparamref name="T"/> from the root provider.
	/// </summary>
	/// <exception cref="InvalidOperationException">
	/// The service is scoped or needs a scoped service, and the container validates scopes, as it does by default from
	/// 12.0. Use <see cref="GetScopedService{T}()"/> or <see cref="GetAsyncScope()"/> instead.
	/// </exception>
	public T? GetService<T>() => GetServiceCore<T>(CurrentTestOutputHelper);

	private T? GetServiceCore<T>(ITestOutputHelper testOutputHelper)
	{
		var serviceProvider = GetServiceProviderCore(testOutputHelper);
		return ScopeErrors.ExplainForRoot(this, isKeyed: false, serviceProvider.GetService<T>);
	}

	/// <summary>
	/// Resolves a keyed service of type <typeparamref name="T"/> from the root provider.
	/// </summary>
	/// <param name="key">The key identifying the registration.</param>
	/// <inheritdoc cref="GetService{T}()" path="/exception"/>
	public T? GetKeyedService<T>([DisallowNull] string key) => GetKeyedServiceCore<T>(key, CurrentTestOutputHelper);

	private T? GetKeyedServiceCore<T>(string key, ITestOutputHelper testOutputHelper)
	{
		var serviceProvider = GetServiceProviderCore(testOutputHelper);
		return ScopeErrors.ExplainForRoot(this, isKeyed: true, () => serviceProvider.GetKeyedService<T>(key));
	}

	/// <summary>
	/// Resolves a scoped service of type <typeparamref name="T"/> from a new scope that stays alive until the
	/// current test finishes (or until the fixture is disposed, when called outside a test).
	/// </summary>
	/// <remarks>
	/// Every call creates its own scope. The scope is disposed after the test class has been disposed, so the
	/// service can still be used in the test class's own cleanup. Do not keep it for use in a later test.
	/// If a test times out, xUnit.net abandons it while it is still running, and the scope is disposed at that point.
	/// This applies to fixtures that xUnit.net creates. The scopes of a fixture you construct yourself are
	/// released when you dispose that fixture.
	/// </remarks>
	/// <returns>The service, or <see langword="null"/> if it is not registered.</returns>
	/// <exception cref="ObjectDisposedException">The fixture has been disposed.</exception>
	public T? GetScopedService<T>() => GetScopedServiceCore<T>(CurrentTestOutputHelper);

	/// <summary>Resolves a service from a new scope that belongs to the current test.</summary>
	internal T? GetScopedServiceCore<T>(ITestOutputHelper testOutputHelper)
	{
		var serviceProvider = GetServiceProviderCore(testOutputHelper);
		var scope = serviceProvider.CreateAsyncScope();
		// Before resolving, so that whatever a failing resolution has already created is released too.
		_testScopes.Track(scope);
		return ScopeErrors.Explain(this, insteadOfRoot: null, scope.ServiceProvider.GetService<T>);
	}

	/// <summary>
	/// Creates and returns a new asynchronous service scope.
	/// Caller is responsible for disposing the returned <see cref="AsyncServiceScope"/>.
	/// </summary>
	public AsyncServiceScope GetAsyncScope()
		=> GetServiceProvider().CreateAsyncScope();

	/// <summary>
	/// Resolves a scoped service of type <typeparamref name="T"/> from a new scope that stays alive until the
	/// current test finishes (or until the fixture is disposed, when called outside a test).
	/// </summary>
	/// <remarks>Deprecated: use <see cref="GetScopedService{T}()"/>, which does the same.</remarks>
	/// <inheritdoc cref="GetServiceProvider(ITestOutputHelper)" path="/param"/>
	/// <returns>The service, or <see langword="null"/> if it is not registered.</returns>
	[Obsolete(Deprecations.GetScopedService, DiagnosticId = Deprecations.DiagnosticId, UrlFormat = Deprecations.UrlFormat)]
	public T? GetScopedService<T>(ITestOutputHelper testOutputHelper) => GetScopedServiceCore<T>(testOutputHelper);

	/// <summary>
	/// Creates and returns a new asynchronous service scope.
	/// Caller is responsible for disposing the returned <see cref="AsyncServiceScope"/>.
	/// </summary>
	/// <remarks>Deprecated: use <see cref="GetAsyncScope()"/>, which does the same.</remarks>
	/// <inheritdoc cref="GetServiceProvider(ITestOutputHelper)" path="/param"/>
	[Obsolete(Deprecations.GetAsyncScope, DiagnosticId = Deprecations.DiagnosticId, UrlFormat = Deprecations.UrlFormat)]
	public AsyncServiceScope GetAsyncScope(ITestOutputHelper testOutputHelper)
		=> GetServiceProviderCore(testOutputHelper).CreateAsyncScope();

	/// <summary>
	/// Resolves a service of type <typeparamref name="T"/> from the root provider.
	/// </summary>
	/// <remarks>Deprecated: use <see cref="GetService{T}()"/>, which does the same.</remarks>
	/// <inheritdoc cref="GetServiceProvider(ITestOutputHelper)" path="/param"/>
	/// <inheritdoc cref="GetService{T}()" path="/exception"/>
	[Obsolete(Deprecations.GetService, DiagnosticId = Deprecations.DiagnosticId, UrlFormat = Deprecations.UrlFormat)]
	public T? GetService<T>(ITestOutputHelper testOutputHelper) => GetServiceCore<T>(testOutputHelper);

	/// <summary>
	/// Resolves a keyed service of type <typeparamref name="T"/> from the root provider.
	/// </summary>
	/// <remarks>Deprecated: use <see cref="GetKeyedService{T}(string)"/>, which does the same.</remarks>
	/// <param name="key">The key identifying the registration.</param>
	/// <param name="testOutputHelper">
	/// Receives what is logged while no test is running, if this call builds the container. Otherwise it is not used.
	/// </param>
	/// <inheritdoc cref="GetService{T}()" path="/exception"/>
	[Obsolete(Deprecations.GetKeyedService, DiagnosticId = Deprecations.DiagnosticId, UrlFormat = Deprecations.UrlFormat)]
	public T? GetKeyedService<T>([DisallowNull] string key, ITestOutputHelper testOutputHelper)
		=> GetKeyedServiceCore<T>(key, testOutputHelper);

	// // TODO: override finalizer only if 'Dispose(bool disposing)' has code to free unmanaged resources
	// ~AbstractDependencyInjectionFixture()
	// {
	//     // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
	//     Dispose(disposing: false);
	// }

	/// <summary>
	/// Called by xUnit.net after the fixture is constructed and before the first test that uses it
	/// runs. Delegates to <see cref="InitializeAsyncCore"/>; override that method for async setup.
	/// </summary>
	public virtual ValueTask InitializeAsync() => InitializeAsyncCore();

	/// <inheritdoc />
	public void Dispose()
	{
		// Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
		try
		{
			Dispose(disposing: true);
		}
		finally
		{
			// Set last, so that nothing changes for cleanup code in derived fixtures.
			_disposed = true;
		}
		GC.SuppressFinalize(this);
	}

	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		if (!_disposedAsync)
		{
			// Scoped services may use singletons while being disposed, so the root provider goes last.
			// Dispose() is a step too, so a failure before it does not skip a derived fixture's Dispose(bool).
			await Cleanup.RunAllAsync([StopAsync, DisposeAsyncCore, _testScopes.DisposeAllAsync, DisposeServiceProviderAsync, DisposeSynchronously]);
			_disposedAsync = true;
		}
		GC.SuppressFinalize(this);
	}

	private ValueTask DisposeSynchronously()
	{
		Dispose();
		return default;
	}

	/// <summary>
	/// The first step of disposal, for whatever is still running and may use services or resources of the fixture.
	/// Must do nothing if there is nothing left to stop.
	/// </summary>
	internal virtual ValueTask StopAsync() => default;

	/// <summary>Synchronous counterpart of <see cref="StopAsync"/>.</summary>
	internal virtual void Stop() { }

	/// <summary>Disposes the container, and with it what owns the container.</summary>
	internal virtual async ValueTask DisposeServiceProviderAsync()
	{
		if (_serviceProvider is not null)
		{
			await _serviceProvider.DisposeAsync();
			_serviceProvider = null;
		}
	}

	/// <summary>Synchronous counterpart of <see cref="DisposeServiceProviderAsync"/>.</summary>
	internal virtual void DisposeServiceProvider() => _serviceProvider?.Dispose();

	// Implemented explicitly to keep these off the public surface of derived fixtures.
	ValueTask INotifyTestLifecycleAsync.OnTestStartingAsync(IXunitTest test) => default;

	// xUnit.net calls this after it has disposed the test class instance, or as soon as the test has timed out.
	ValueTask INotifyTestLifecycleAsync.OnTestFinishedAsync(IXunitTest test)
		=> ReleaseTestScopesAsync(test);

	ValueTask INotifyTestCaseLifecycleAsync.OnTestCaseStartingAsync(IXunitTestCase testCase) => default;

	// Releases what is left, because nothing else said that the test finished. Xunit.StaFact never does.
	ValueTask INotifyTestCaseLifecycleAsync.OnTestCaseFinishedAsync(IXunitTestCase testCase)
		=> _testScopes.DisposeTestCaseScopesAsync(testCase);

	ValueTask INotifyTestMethodLifecycleAsync.OnTestMethodStartingAsync(IXunitTestMethod testMethod) => default;

	// xUnit.net calls this after all tests of the method, and also if it could not read the rows of a theory.
	ValueTask INotifyTestMethodLifecycleAsync.OnTestMethodFinishedAsync(IXunitTestMethod testMethod)
		=> _testScopes.DisposeTestScopesAsync(testMethod);

	/// <summary>
	/// The services of a new scope for the rows of a theory, which is released once all tests of the theory have finished.
	/// </summary>
	/// <param name="testMethod">The theory, as given by <see cref="TestContext.Current"/>.</param>
	internal IServiceProvider CreateTheoryScope(ITestMethod testMethod)
	{
		var scope = GetServiceProvider().CreateAsyncScope();
		_testScopes.Track(scope, testMethod);
		return scope.ServiceProvider;
	}

	/// <summary>
	/// Whether a derived fixture has replaced the hook above, so that nothing tells this class that a test finished.
	/// </summary>
	internal bool TestFinishedHookIsReplaced
	{
		get
		{
			var hooks = GetType().GetInterfaceMap(typeof(INotifyTestLifecycleAsync));
			var index = Array.FindIndex(hooks.InterfaceMethods, method => method.Name == nameof(INotifyTestLifecycleAsync.OnTestFinishedAsync));
			return hooks.TargetMethods[index].DeclaringType != typeof(TestBedFixture);
		}
	}

	/// <summary>
	/// Disposes the scopes that belong to a test. Safe to call more than once: only the first call has an effect.
	/// </summary>
	/// <param name="test">The test, as given by <see cref="TestScopeTracker.CurrentTest"/> or a notification.</param>
	internal ValueTask ReleaseTestScopesAsync(object test) => _testScopes.DisposeTestScopesAsync(test);

	/// <summary>
	/// The services of the one scope that belongs to a test, which is created on first use.
	/// </summary>
	/// <param name="test">The test, as given by <see cref="TestScopeTracker.CurrentTest"/>.</param>
	/// <param name="testOutputHelper">The test output helper used for logging and provider access.</param>
	internal IServiceProvider GetTestScope(object test, ITestOutputHelper testOutputHelper)
		=> _testScopes.GetOrCreateSharedScope(test, GetServiceProviderCore(testOutputHelper)).ServiceProvider;

	/// <summary>
	/// The same as <see cref="GetTestScope"/>, but for a new instance of the test class. If the test runs again without
	/// having released its scope, the new instance does not get the old one.
	/// </summary>
	internal IServiceProvider StartTestScope(object test, ITestOutputHelper testOutputHelper)
		=> _testScopes.StartSharedScope(test, GetServiceProviderCore(testOutputHelper)).ServiceProvider;

	/// <summary>
	/// The services of the scope that belongs to a test, or <see langword="null"/> if nothing has asked for it yet.
	/// </summary>
	/// <param name="test">The test, as given by <see cref="TestScopeTracker.CurrentTest"/>.</param>
	internal IServiceProvider? FindTestScope(object test) => _testScopes.FindSharedScope(test)?.ServiceProvider;

	/// <summary>
	/// The same as <see cref="GetTestScope"/>, or <see langword="null"/> if <see cref="UsePerTestScope"/> is off.
	/// </summary>
	internal IServiceProvider? GetTestScopeIfEnabled(object test, ITestOutputHelper testOutputHelper)
	{
		// First, because the switch is read when the container is built.
		GetServiceProviderCore(testOutputHelper);
		return _usePerTestScope == true ? GetTestScope(test, testOutputHelper) : null;
	}

	/// <summary>
	/// Adds services to the service collection. Called once before building the provider.
	/// </summary>
	protected abstract void AddServices(IServiceCollection services, IConfiguration configuration);

	/// <summary>
	/// Returns the test application settings descriptors (JSON files) to include.
	/// </summary>
	protected virtual IEnumerable<TestAppSettings> GetTestAppSettings() => [];

	/// <summary>
	/// Override to asynchronously prepare resources before the service container is built.
	/// Runs exactly once, after construction and before the first test resolves anything, so values
	/// produced here (connection strings, started containers) can be consumed by <see cref="AddServices"/>.
	/// The container does not exist yet, so services cannot be resolved from within this method.
	/// If initialization fails partway, release anything already created before letting the exception
	/// propagate. Default implementation does nothing.
	/// </summary>
	protected virtual ValueTask InitializeAsyncCore() => new();

	/// <summary>
	/// Override to asynchronously clean up resources created by the fixture.
	/// Default implementation does nothing.
	/// </summary>
	protected virtual ValueTask DisposeAsyncCore() => new();

	/// <summary>
	/// Allows derived fixtures to customize logging by adding or decorating providers.
	/// </summary>
	protected virtual ILoggingBuilder AddLoggingProvider(ILoggingBuilder loggingBuilder, ILoggerProvider loggerProvider)
		=> loggingBuilder.AddProvider(loggerProvider);

	/// <summary>
	/// Override to configure the built-in test-output logger, for example its minimum level or timestamps.
	/// The default leaves all options unchanged.
	/// </summary>
	/// <remarks>
	/// Called once, when the container is built, after <see cref="Configuration"/> is available and before
	/// <see cref="AddServices"/>. Changing the options afterwards has no effect.
	/// </remarks>
	/// <param name="options">The options to modify.</param>
	protected virtual void ConfigureOutputLogger(OutputLoggerOptions options) { }

	/// <summary>
	/// Override to add user secrets to the provided configuration builder when needed.
	/// Default implementation does nothing.
	/// </summary>
	protected virtual void AddUserSecrets(IConfigurationBuilder configurationBuilder) { }

	/// <summary>
	/// Controls the order in which configuration sources are added, and therefore which one wins
	/// when the same key appears in more than one.
	/// </summary>
	/// <remarks>
	/// <para>
	/// When <see langword="true"/> (the default from 12.0) the order is the standard .NET one: the JSON files from
	/// <see cref="GetTestAppSettings"/>, then user secrets, then environment variables, so user secrets
	/// override the JSON files.
	/// </para>
	/// <para>
	/// Override and return <see langword="false"/> to use the order of 11.x: user secrets, then the JSON files,
	/// then environment variables, so a value in a JSON file overrides the same key in user secrets.
	/// </para>
	/// </remarks>
	protected virtual bool UseStandardConfigurationPrecedence => true;

	/// <summary>
	/// Whether each test gets its own service scope. If so, <see cref="InjectAttribute"/> properties and the
	/// <c>GetService</c>, <c>GetKeyedService</c> and <c>ResolveService</c> helpers of
	/// <see cref="TestBedWithDI{TFixture}"/> resolve from that scope, which is released after the test class
	/// has been disposed. Defaults to <see langword="true"/> from 12.0.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Override and return <see langword="false"/> to get the behavior of 11.x: those members resolve from the root
	/// container, so scoped services, and the state in them, are shared by every test that uses the fixture. Unless
	/// <see cref="GetServiceProviderOptions"/> is overridden too, this also turns the validation of scopes off, because
	/// the root container would otherwise refuse scoped services.
	/// </para>
	/// <para>
	/// Each row of a theory is a test of its own. Methods called on the fixture itself are not affected, and
	/// <c>GetScopedService</c> still creates a new scope for every call. If a test times out, xUnit.net abandons it
	/// while it is still running, and its scope is released at that point. The scopes of a fixture you construct
	/// yourself are released when you dispose that fixture.
	/// </para>
	/// <para>
	/// A test class with injected constructor parameters uses the scope of the test whatever this property says.
	/// </para>
	/// <para>
	/// Read once, when the container is built, after <see cref="Configuration"/> is available.
	/// </para>
	/// </remarks>
	protected virtual bool UsePerTestScope => true;

	/// <summary>
	/// Returns the <see cref="ServiceProviderOptions"/> used when the container is built. From 12.0 the default sets
	/// <see cref="ServiceProviderOptions.ValidateScopes"/>, so that resolving a scoped service from the root provider, or
	/// into a singleton, throws.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Override and return <c>new() { ValidateScopes = false }</c> to get the behavior of 11.x, in which such a service
	/// lives as long as the fixture. The default does not validate scopes either if <see cref="UsePerTestScope"/> is
	/// <see langword="false"/>.
	/// </para>
	/// <para>
	/// An override can also set <see cref="ServiceProviderOptions.ValidateOnBuild"/>, so that missing dependencies are
	/// reported when the container is built rather than on first use. The returned options replace the default ones, so
	/// set <see cref="ServiceProviderOptions.ValidateScopes"/> as well.
	/// </para>
	/// </remarks>
	/// <returns>
	/// The options to build the container with, or <see langword="null"/> to use the container's own defaults, under which
	/// neither validation is performed. In a <see cref="TestBedHostFixture"/> or a fixture for an ASP.NET Core application,
	/// <see langword="null"/> is the default and leaves the options to the host.
	/// </returns>
	protected virtual ServiceProviderOptions? GetServiceProviderOptions() => DefaultServiceProviderOptions;

	/// <summary>
	/// What <see cref="GetServiceProviderOptions"/> returns by default. Not an override of that method in
	/// <see cref="TestBedHostFixture"/>, because fixtures compiled against 11.x would skip it when they call the base method.
	/// </summary>
	internal virtual ServiceProviderOptions? DefaultServiceProviderOptions
		=> new() { ValidateScopes = _usePerTestScope ?? UsePerTestScope };

	/// <summary>Adds the files from <see cref="GetTestAppSettings"/>, without the entries that name no file.</summary>
	internal void AddTestAppSettings(IConfigurationBuilder configurationBuilder)
	{
		foreach (var configurationFile in GetTestAppSettings().Where(appSetting => !string.IsNullOrEmpty(appSetting.Filename)))
		{
			configurationBuilder.AddJsonFile(configurationFile.Filename!, optional: configurationFile.IsOptional);
		}
	}

	private IConfigurationRoot GetConfigurationRoot()
	{
		var useStandardPrecedence = UseStandardConfigurationPrecedence;
		if (!useStandardPrecedence)
		{
			// Same hook order as in 11.x: user secrets first, then the JSON files, then environment variables.
			AddUserSecrets(ConfigurationBuilder);
		}
		AddTestAppSettings(ConfigurationBuilder);
		if (useStandardPrecedence)
		{
			AddUserSecrets(ConfigurationBuilder);
		}
		ConfigurationBuilder.AddEnvironmentVariables();
		return ConfigurationBuilder.Build();
	}

	/// <summary>
	/// Disposes managed resources created by the fixture: any remaining test scopes, then the root service provider.
	/// </summary>
	protected virtual void Dispose(bool disposing)
	{
		if (!_disposedValue)
		{
			if (disposing)
			{
				// TODO: dispose managed state (managed objects)
				Cleanup.RunAll([Stop, _testScopes.DisposeAll, DisposeServiceProvider]);
				_services.Clear();
			}

			_disposedValue = true;
		}
	}
}
