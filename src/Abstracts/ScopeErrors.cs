namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// Adds to the errors of a container that validates scopes what the user can do about them. The container does not say
/// that, and from 12.0 fixtures validate scopes unless they opt out.
/// </summary>
internal static class ScopeErrors
{
	private const string MigrationGuide = "https://github.com/Umplify/xunit-dependency-injection#migrating-to-120";

	private const string TheFixtureUsesTheRoot =
		"This method of the fixture uses the root container, which does not provide scoped services.";

	private const string InsteadOfGetService =
		$"{TheFixtureUsesTheRoot} Use GetScopedService<T>() or GetAsyncScope() of the fixture instead, or an [Inject] property or " +
		"GetService<T>() of a test class derived from TestBedWithDI.";

	// GetScopedService has no key. It would return another service or null.
	private const string InsteadOfGetKeyedService =
		$"{TheFixtureUsesTheRoot} Use ServiceProvider.GetKeyedService<T>(key) of a scope from GetAsyncScope() instead, or an " +
		"[Inject(key)] property or GetKeyedService<T>(key) of a test class derived from TestBedWithDI.";

	private const string AboutSingletons =
		"singleton cannot use a scoped service, because it would keep it for good. Register the singleton as scoped, or the " +
		"scoped service as a singleton.";

	/// <summary>Resolves a service for a method of the fixture that uses the root container.</summary>
	public static T? ExplainForRoot<T>(TestBedFixture fixture, bool isKeyed, Func<T?> resolve)
		=> Explain(fixture, isKeyed ? InsteadOfGetKeyedService : InsteadOfGetService, resolve);

	/// <summary>Resolves a service. If the container refuses because of a scope, the exception also says what to do.</summary>
	/// <param name="fixture">The fixture that owns the container.</param>
	/// <param name="insteadOfRoot">
	/// If the service comes from the root container: sentences that say what to use instead. Otherwise <see langword="null"/>.
	/// </param>
	/// <param name="resolve">Resolves the service.</param>
	public static T? Explain<T>(TestBedFixture fixture, string? insteadOfRoot, Func<T?> resolve)
	{
		try
		{
			return resolve();
		}
		catch (InvalidOperationException exception) when (IsScopeError(exception))
		{
			throw new InvalidOperationException(exception.Message + GetAdvice(exception, typeof(T), fixture, insteadOfRoot), exception);
		}
	}

	/// <summary>
	/// What to append to the message of an exception, with a leading space. Empty if it has nothing to do with scopes.
	/// </summary>
	/// <param name="exception">The exception, as thrown by the container.</param>
	/// <param name="serviceType">The service that was asked for.</param>
	/// <param name="fixture">The fixture that owns the container.</param>
	/// <param name="insteadOfRoot">See <see cref="Explain"/>.</param>
	public static string GetAdvice(Exception exception, Type serviceType, TestBedFixture fixture, string? insteadOfRoot)
	{
		if (!IsScopeError(exception))
		{
			return "";
		}
		string advice;
		if (insteadOfRoot is null || exception.Message.StartsWith("Cannot consume", StringComparison.Ordinal))
		{
			// In a scope, only the factory of a singleton still asks the root container.
			advice = $"A {AboutSingletons}";
		}
		else if (exception.Message.Contains($"'{serviceType}'", StringComparison.Ordinal))
		{
			advice = insteadOfRoot;
		}
		else
		{
			// A factory has asked for another service. It can be the one of a singleton, for which a scope is no help.
			advice = $"{insteadOfRoot} If a singleton needs it: a {AboutSingletons}";
		}
		return $" {advice} To turn this validation off, override GetServiceProviderOptions() in " +
			$"{fixture.GetType().Name} and return new() {{ ValidateScopes = false }}. See {MigrationGuide}";
	}

	/// <summary>
	/// Whether the container refused to resolve a service because of a scope. Only its message tells, which is not localized.
	/// If a later version words it differently, the advice is missing, but nothing else changes.
	/// </summary>
	public static bool IsScopeError(Exception exception)
		=> exception is InvalidOperationException { Source: "Microsoft.Extensions.DependencyInjection" }
			&& exception.Message.StartsWith("Cannot ", StringComparison.Ordinal)
			&& exception.Message.Contains("scoped service '", StringComparison.Ordinal);
}
