using System.Reflection;
using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// Creates test classes. Constructor parameters that xUnit.net has no value for get a service from the scope of the
/// test. The rest is up to the activator that was installed before this one.
/// </summary>
internal sealed class TestClassActivator(ITypeActivator inner) : ITypeActivator
{
	private static readonly Lock InstallLock = new();
	private static bool _installed;

	/// <summary>Wraps the current activator, once in the lifetime of the process.</summary>
	public static void Install()
	{
		lock (InstallLock)
		{
			if (!_installed)
			{
				TypeActivator.Current = new TestClassActivator(TypeActivator.Current);
				_installed = true;
			}
		}
	}

	public object CreateInstance(
		ConstructorInfo constructor,
		object?[]? arguments,
		Func<Type, IReadOnlyCollection<ParameterInfo>, string> missingArgumentMessageFormatter)
	{
		var parameters = constructor.GetParameters();
		// xUnit.net creates fixtures through this method as well. Those are not injected into.
		if (TestContext.Current is not { Test: { } test, TestClass: IXunitTestClass testClass }
			|| testClass.Class != constructor.ReflectedType
			|| !IsOnFor(testClass)
			|| arguments?.Length != parameters.Length
			|| !parameters.Where((parameter, index) => HasNoValue(parameter, arguments[index])).Any())
		{
			return inner.CreateInstance(constructor, arguments, missingArgumentMessageFormatter);
		}

		var fixture = TestFixtures.Select(testClass, arguments, out var reasonForNoFixture);
		return inner.CreateInstance(
			constructor,
			fixture is null ? arguments : Inject(fixture, test, testClass.Class, parameters, arguments),
			// Not an error yet: the inner activator may supply what is still missing.
			(type, missing) => $"{missingArgumentMessageFormatter(type, missing)}. {Explain(type, missing, fixture, reasonForNoFixture)}");
	}

	/// <summary>
	/// This activator serves the whole process, which can run the tests of other assemblies too.
	/// </summary>
	private static bool IsOnFor(IXunitTestClass testClass)
		=> testClass.TestCollection.TestAssembly.AssemblyFixtureTypes.Contains(typeof(ConstructorInjectionFixture));

	/// <summary>
	/// For a parameter it has no value for, xUnit.net passes <see cref="Missing"/>, or the default if there is one.
	/// </summary>
	private static bool HasNoValue(ParameterInfo parameter, object? argument)
		=> argument is Missing
			|| (parameter.HasDefaultValue && Equals(argument, parameter.DefaultValue))
			|| (parameter.IsOptional && argument is null);

	private static object?[] Inject(TestBedFixture fixture, object test, Type testClass, ParameterInfo[] parameters, object?[] arguments)
	{
		var testOutputHelper = TestContext.Current.TestOutputHelper ?? NullTestOutputHelper.Instance;
		var registrations = fixture.GetServiceProvider(testOutputHelper).GetRequiredService<IServiceProviderIsKeyedService>();
		// Only if there is something to inject. Otherwise the [Inject] properties of the class would use the scope as
		// well, instead of the root container.
		IServiceProvider? scope = null;
		object?[] completed = [.. arguments];
		for (var index = 0; index < parameters.Length; index++)
		{
			var parameter = parameters[index];
			if (HasNoValue(parameter, arguments[index]) && registrations.IsKeyedService(parameter.ParameterType, GetKey(parameter)))
			{
				scope ??= fixture.StartTestScope(test, testOutputHelper);
				completed[index] = Resolve(scope, parameter, testClass, fixture) ?? DefaultOf(parameter, arguments[index]);
			}
		}
		return completed;

		object? DefaultOf(ParameterInfo parameter, object? argument)
			=> argument is not Missing
				? argument
				: throw new InvalidOperationException(
					$"Cannot inject the constructor parameter {Describe(parameter)} of {testClass.Name}: " +
					$"its registration in {fixture.GetType().Name} returned null.");
	}

	private static object? Resolve(IServiceProvider services, ParameterInfo parameter, Type testClass, TestBedFixture fixture)
	{
		try
		{
			return ((IKeyedServiceProvider)services).GetKeyedService(parameter.ParameterType, GetKey(parameter));
		}
		catch (Exception exception)
		{
			throw new InvalidOperationException(
				$"Cannot inject the constructor parameter {Describe(parameter)} of {testClass.Name}: resolving it from " +
				$"{fixture.GetType().Name} failed. {exception.Message}", exception);
		}
	}

	/// <summary>The key to resolve the parameter with. <see langword="null"/> stands for the service without a key.</summary>
	private static object? GetKey(ParameterInfo parameter)
		=> parameter.GetCustomAttribute<FromKeyedServicesAttribute>()?.Key
			?? parameter.GetCustomAttribute<FromKeyedServiceAttribute>()?.Key;

	private static string Explain(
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
			// Declaring a fixture that the class takes would also settle this, so it is not worth a second sentence.
			sentences.Add(reasonForNoFixture);
		}
		return string.Join(" ", sentences);
	}

	private static string Describe(ParameterInfo parameter)
		=> $"{parameter.ParameterType.Name} {parameter.Name}" + (GetKey(parameter) is { } key ? $" (key \"{key}\")" : "");
}
