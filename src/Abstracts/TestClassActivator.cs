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
			(type, missing) => $"{missingArgumentMessageFormatter(type, missing)}. {InjectedParameter.Explain(type, missing, fixture, reasonForNoFixture)}");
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
		var registrations = fixture.GetServiceProviderCore(testOutputHelper).GetRequiredService<IServiceProviderIsKeyedService>();
		// Only if there is something to inject. Otherwise the [Inject] properties of the class would use the scope as
		// well, instead of the root container.
		IServiceProvider? scope = null;
		object?[] completed = [.. arguments];
		for (var index = 0; index < parameters.Length; index++)
		{
			var parameter = parameters[index];
			if (HasNoValue(parameter, arguments[index]) && InjectedParameter.IsRegistered(registrations, parameter))
			{
				scope ??= fixture.StartTestScope(test, testOutputHelper);
				completed[index] = InjectedParameter.Resolve(
					scope, parameter, fixture, "constructor parameter", testClass.Name,
					hasDefault: arguments[index] is not Missing, defaultValue: arguments[index]);
			}
		}
		return completed;
	}
}
