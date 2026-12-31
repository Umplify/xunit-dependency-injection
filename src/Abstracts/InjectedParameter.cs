using System.Reflection;

namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// What constructor injection and <see cref="ServiceDataAttribute"/> have in common: how a parameter gets a service, and
/// how an error describes it.
/// </summary>
internal static class InjectedParameter
{
	public static bool IsRegistered(IServiceProviderIsKeyedService registrations, ParameterInfo parameter)
		=> registrations.IsKeyedService(parameter.ParameterType, GetKey(parameter));

	/// <summary>Resolves the service of a parameter that <see cref="IsRegistered"/>.</summary>
	/// <param name="services">The scope to resolve from.</param>
	/// <param name="parameter">The parameter.</param>
	/// <param name="fixture">The fixture that <paramref name="services"/> belongs to.</param>
	/// <param name="kind">What errors call the parameter, for example "constructor parameter".</param>
	/// <param name="owner">What errors say the parameter belongs to.</param>
	/// <param name="hasDefault">Whether the parameter has a default value.</param>
	/// <param name="defaultValue">The value to return if the registration returns <see langword="null"/>.</param>
	public static object? Resolve(
		IServiceProvider services, ParameterInfo parameter, TestBedFixture fixture, string kind, string owner,
		bool hasDefault, object? defaultValue)
	{
		object? service;
		try
		{
			service = ((IKeyedServiceProvider)services).GetKeyedService(parameter.ParameterType, GetKey(parameter));
		}
		catch (Exception exception)
		{
			throw new InvalidOperationException(
				$"Cannot inject the {kind} {Describe(parameter)} of {owner}: resolving it from " +
				$"{fixture.GetType().Name} failed. {exception.Message}" +
				ScopeErrors.GetAdvice(exception, parameter.ParameterType, fixture, insteadOfRoot: null), exception);
		}
		if (service is null && !hasDefault)
		{
			throw new InvalidOperationException(
				$"Cannot inject the {kind} {Describe(parameter)} of {owner}: " +
				$"its registration in {fixture.GetType().Name} returned null.");
		}
		return service ?? defaultValue;
	}

	/// <summary>Says why parameters have no value.</summary>
	/// <param name="testClass">The test class whose fixtures were used.</param>
	/// <param name="missing">The parameters without a value.</param>
	/// <param name="fixture">The fixture that supplies the test class, if any.</param>
	/// <param name="reasonForNoFixture">If there is none: a sentence that says why.</param>
	public static string Explain(
		Type testClass, IReadOnlyCollection<ParameterInfo> missing, TestBedFixture? fixture, string? reasonForNoFixture)
	{
		var undeclaredFixtures = missing.Where(parameter => parameter.ParameterType.IsAssignableTo(typeof(TestBedFixture))).ToArray();
		var services = missing.Except(undeclaredFixtures).ToArray();

		var sentences = undeclaredFixtures.Select(parameter => parameter.ParameterType.Name).Select(name =>
			$"{name} is not declared as a fixture of {testClass.Name}. Let the class implement IClassFixture<{name}>, " +
			"or declare exactly that type as a collection or assembly fixture.").ToList();
		if (fixture is not null && services.Length > 0)
		{
			sentences.Add(
				$"{fixture.GetType().Name}, which supplies {testClass.Name}, does not register: " +
				$"{string.Join(", ", services.Select(Describe))}.");
		}
		else if (reasonForNoFixture is not null && undeclaredFixtures.Length == 0)
		{
			// Declaring a fixture that is asked for would also settle this, so it is not worth a second sentence.
			sentences.Add(reasonForNoFixture);
		}
		return string.Join(" ", sentences);
	}

	private static string Describe(ParameterInfo parameter)
		=> $"{parameter.ParameterType.Name} {parameter.Name}" + (GetKey(parameter) is { } key ? $" (key \"{key}\")" : "");

	/// <summary>The key to resolve the parameter with. <see langword="null"/> stands for the service without a key.</summary>
	private static object? GetKey(ParameterInfo parameter)
		=> parameter.GetCustomAttribute<FromKeyedServicesAttribute>()?.Key
			?? parameter.GetCustomAttribute<FromKeyedServiceAttribute>()?.Key;
}
