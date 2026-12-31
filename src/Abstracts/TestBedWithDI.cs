using System.Reflection;

namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// Enhanced test bed that supports property injection through <see cref="InjectAttribute"/>
/// while maintaining compatibility with the existing fixture-based approach.
/// </summary>
/// <typeparam name="TFixture">The fixture type derived from TestBedFixture</typeparam>
public abstract class TestBedWithDI<TFixture> : TestBed<TFixture>
	where TFixture : TestBedFixture
{
	// Taken when the instance is created, because it can be asked for services by code that runs without the context
	// of the test, for example a callback from a test server.
	private readonly object _test = TestScopeTracker.CurrentTest;

	// Kept, so that a test that is abandoned after a timeout does not get a second scope once this one is released.
	private IServiceProvider? _testScope;

	/// <summary>
	/// Initializes the test bed and performs property injection for properties marked with <see cref="InjectAttribute"/>.
	/// </summary>
	/// <param name="testOutputHelper">The xUnit test output helper.</param>
	/// <param name="fixture">The fixture instance supplying services.</param>
	protected TestBedWithDI(ITestOutputHelper testOutputHelper, TFixture fixture)
		: base(testOutputHelper, fixture) =>
		// Resolve and inject dependencies for derived classes
		InjectDependencies();

	/// <summary>
	/// Initializes the test bed with the output helper of the test that is being run, taken from
	/// <see cref="TestContext.Current"/>, and performs property injection for members marked with
	/// <see cref="InjectAttribute"/>. Derived test classes only need to accept the fixture.
	/// </summary>
	/// <param name="fixture">The fixture instance supplying services.</param>
	/// <exception cref="InvalidOperationException">
	/// No test output helper is available, because the instance is not being created by xUnit.net for a test.
	/// </exception>
	protected TestBedWithDI(TFixture fixture)
		: base(fixture) =>
		InjectDependencies();

	/// <summary>
	/// Injects dependencies into properties marked with [Inject] attribute
	/// </summary>
	private void InjectDependencies()
	{
		var derivedType = GetType();

		// If constructor parameters were injected, the test has a scope by now, and a test uses only one.
		// The fixture is null if a test creates the class itself without one.
		_testScope = _fixture?.FindTestScope(_test);

		// Inject dependencies into properties marked with [Inject] attribute
		InjectProperties(derivedType);
	}

	/// <summary>
	/// Injects dependencies into properties marked with [Inject] attribute
	/// </summary>
	private void InjectProperties(Type derivedType)
	{
		foreach (var property in GetInjectableProperties(derivedType))
		{
			var injectAttribute = property.GetCustomAttribute<InjectAttribute>()!;
			var service = injectAttribute.Required
				? ResolveRequiredService(property, injectAttribute.Key)
				: ResolveService(property.PropertyType, injectAttribute.Key);
			if (service != null)
			{
				property.SetValue(this, service);
			}
		}
	}

	/// <summary>
	/// Finds the writable [Inject] properties of a test class and its base classes, most derived first.
	/// </summary>
	/// <remarks>
	/// Each class is examined on its own because reflection over a derived type leaves out the private
	/// properties of its base classes and reports their private setters as missing.
	/// </remarks>
	private static IEnumerable<PropertyInfo> GetInjectableProperties(Type derivedType)
	{
		// An overridden property appears once per class that declares it; only the most derived one counts.
		HashSet<MethodInfo> setters = [];
		for (var type = derivedType; type is not null && type != typeof(TestBedWithDI<TFixture>); type = type.BaseType)
		{
			var declaredProperties = type.GetProperties(
				BindingFlags.DeclaredOnly | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
			foreach (var property in declaredProperties)
			{
				if (property.GetCustomAttribute<InjectAttribute>() is not null
					&& property.SetMethod is { } setter
					&& setters.Add(setter.GetBaseDefinition()))
				{
					yield return property;
				}
			}
		}
	}

	private const string OptionalPropertyAdvice = " If the test can do without it, set Required = false on [Inject].";

	private object ResolveRequiredService(PropertyInfo property, string? key)
	{
		var target = $"Cannot inject required property {property.DeclaringType?.Name}.{property.Name}";
		var service = string.IsNullOrEmpty(key)
			? property.PropertyType.Name
			: $"{property.PropertyType.Name} with key \"{key}\"";
		if (_fixture is null)
		{
			throw new InvalidOperationException($"{target}: the test class was created without a fixture.{OptionalPropertyAdvice}");
		}
		object? resolved;
		try
		{
			resolved = ResolveServiceCore(property.PropertyType, key);
		}
		catch (Exception exception)
		{
			// The way out for other errors is of no use for this one: the property would only be null.
			var advice = ScopeErrors.IsScopeError(exception)
				? ScopeErrors.GetAdvice(exception, property.PropertyType, _fixture, InsteadOfRoot)
				: OptionalPropertyAdvice;
			throw new InvalidOperationException(
				$"{target}: resolving {service} from {typeof(TFixture).Name} failed. {exception.Message}{advice}", exception);
		}
		return resolved ?? throw new InvalidOperationException(
			$"{target}: {service} is not registered in {typeof(TFixture).Name}.{OptionalPropertyAdvice}");
	}

	/// <summary>The scope of the test if the fixture gives it one, otherwise the fixture's root provider.</summary>
	private IServiceProvider GetServices()
		=> (_testScope ??= _fixture.GetTestScopeIfEnabled(_test, _testOutputHelper)) ?? _fixture.GetServiceProviderCore(_testOutputHelper);

	/// <summary>
	/// What to do if the root container refuses a scoped service. <see langword="null"/> if the test has a scope.
	/// </summary>
	private string? InsteadOfRoot
		=> _testScope is null
			? $"The test class uses the root container, which does not provide scoped services, because UsePerTestScope is false in " +
				$"{_fixture.GetType().Name}. Let it be true, which is the default, or resolve the service from a scope of GetAsyncScope()."
			: null;

	private object? ResolveServiceCore(Type serviceType, string? key)
	{
		var serviceProvider = GetServices();
		return string.IsNullOrEmpty(key)
			? serviceProvider.GetService(serviceType)
			: ((IKeyedServiceProvider)serviceProvider).GetKeyedService(serviceType, key);
	}

	/// <summary>
	/// Resolves a service from the scope of the test, or from the fixture's service provider if the fixture turns
	/// <see cref="TestBedFixture.UsePerTestScope"/> off and no constructor parameters were injected.
	/// </summary>
	/// <remarks>
	/// If the container refuses because it validates scopes, the result is <see langword="null"/> too, and the test output
	/// says why.
	/// </remarks>
	/// <param name="serviceType">The type of service to resolve</param>
	/// <param name="key">Optional key for keyed services</param>
	/// <returns>The resolved service instance or null</returns>
	protected object? ResolveService(Type serviceType, string? key = null)
	{
		try
		{
			return ResolveServiceCore(serviceType, key);
		}
		catch (Exception exception)
		{
			// Return null if service cannot be resolved
			if (ScopeErrors.IsScopeError(exception))
			{
				WriteToTestOutput(
					$"{serviceType.Name} was not resolved from {_fixture.GetType().Name}. {exception.Message}" +
					ScopeErrors.GetAdvice(exception, serviceType, _fixture, InsteadOfRoot));
			}
			return null;
		}
	}

	private void WriteToTestOutput(string message)
	{
		try
		{
			_testOutputHelper?.WriteLine(message);
		}
		catch (InvalidOperationException)
		{
			// The test has finished.
		}
	}

	/// <summary>
	/// Resolves a service of type <typeparamref name="T"/> from the scope of the test, or from the fixture's service provider
	/// if the fixture turns <see cref="TestBedFixture.UsePerTestScope"/> off and no constructor parameters were injected.
	/// </summary>
	/// <typeparam name="T">The service type</typeparam>
	/// <returns>The resolved service instance</returns>
	protected T? GetService<T>()
	{
		var services = GetServices();
		return ScopeErrors.Explain(_fixture, InsteadOfRoot, services.GetService<T>);
	}

	/// <summary>
	/// Convenience helper to resolve a scoped service of type <typeparamref name="T"/> from a new scope that
	/// stays alive until the current test finishes, including the test class's own cleanup.
	/// </summary>
	/// <typeparam name="T">The service type</typeparam>
	/// <returns>The resolved service instance</returns>
	protected T? GetScopedService<T>() => _fixture.GetScopedServiceCore<T>(_testOutputHelper);

	/// <summary>
	/// Resolves a keyed service of type <typeparamref name="T"/> from the scope of the test, or from the fixture's service
	/// provider if the fixture turns <see cref="TestBedFixture.UsePerTestScope"/> off and no constructor parameters were injected.
	/// </summary>
	/// <typeparam name="T">The service type</typeparam>
	/// <param name="key">The service key</param>
	/// <returns>The resolved service instance</returns>
	protected T? GetKeyedService<T>(string key)
	{
		var services = GetServices();
		return ScopeErrors.Explain(_fixture, InsteadOfRoot, () => services.GetKeyedService<T>(key));
	}
}