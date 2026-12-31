using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// Finds the fixtures derived from <see cref="TestBedFixture"/> that xUnit.net created for the test class that is running.
/// </summary>
internal static class TestFixtures
{
	/// <summary>
	/// Selects the fixture that supplies the services of <paramref name="testClass"/>: the one it names, otherwise the
	/// nearest one.
	/// </summary>
	/// <param name="testClass">The test class.</param>
	/// <param name="constructorArguments">What xUnit.net passes to its constructor.</param>
	/// <param name="reasonForNone">If there is no such fixture, or no clear choice: a sentence that says why.</param>
	public static TestBedFixture? Select(IXunitTestClass testClass, object?[] constructorArguments, out string? reasonForNone)
	{
		reasonForNone = null;

		var namedByBaseClass = GetFixtureTypeOfTestBed(testClass.Class);
		var taken = constructorArguments.OfType<TestBedFixture>().Distinct();
		if (namedByBaseClass is not null)
		{
			// The class can pass a derived fixture to its base class, which then resolves from that one.
			taken = taken.Where(namedByBaseClass.IsInstanceOfType);
		}
		if (taken.ToArray() is [var namedByParameter])
		{
			return namedByParameter;
		}
		if (namedByBaseClass is not null)
		{
			return Get(namedByBaseClass);
		}

		var (level, types) = GetLevels(testClass).FirstOrDefault(level => level.Types.Length > 0);
		if (types is [var nearest])
		{
			return Get(nearest);
		}

		reasonForNone = types is null
			? $"{testClass.Class.Name} has no fixture derived from {nameof(TestBedFixture)} that could supply services."
			: $"Cannot tell which fixture supplies {testClass.Class.Name}: it has more than one {level} fixture derived from " +
				$"{nameof(TestBedFixture)} ({string.Join(", ", types.Select(type => type.Name))}). To choose one, make it the only one " +
				"of them that the constructor takes, or derive the class from TestBed<TFixture>.";
		return null;
	}

	/// <summary>
	/// Makes the same choice before xUnit.net has gathered the constructor arguments of a test, in a test method that is
	/// about to start.
	/// </summary>
	public static async ValueTask<(TestBedFixture? Fixture, string? ReasonForNone)> SelectAsync(IXunitTestClass testClass)
	{
		List<object?> constructorArguments = [];
		foreach (var parameter in testClass.Constructors?.FirstOrDefault()?.GetParameters() ?? [])
		{
			if (IsTestBedFixture(parameter.ParameterType))
			{
				constructorArguments.Add(await TestContext.Current.GetFixture(parameter.ParameterType));
			}
		}
		var fixture = Select(testClass, [.. constructorArguments], out var reasonForNone);
		return (fixture, reasonForNone);
	}

	/// <summary>The <c>TFixture</c> of a class derived from <see cref="TestBed{TFixture}"/>.</summary>
	private static Type? GetFixtureTypeOfTestBed(Type testClass)
	{
		for (var type = testClass.BaseType; type is not null; type = type.BaseType)
		{
			if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(TestBed<>))
			{
				var fixtureType = type.GenericTypeArguments[0];
				return IsTestBedFixture(fixtureType) ? fixtureType : null;
			}
		}
		return null;
	}

	/// <summary>The declared fixture types, nearest level first.</summary>
	private static IEnumerable<(string Name, Type[] Types)> GetLevels(IXunitTestClass testClass)
	{
		var collection = testClass.TestCollection;
		return
		[
			("class", [.. testClass.ClassFixtureTypes.Where(IsTestBedFixture).Distinct()]),
			("collection", [.. collection.CollectionFixtureTypes.Where(IsTestBedFixture).Distinct()]),
			("assembly", [.. collection.TestAssembly.AssemblyFixtureTypes.Where(IsTestBedFixture).Distinct()]),
		];
	}

	private static bool IsTestBedFixture(Type type)
		=> type.IsAssignableTo(typeof(TestBedFixture)) && !type.ContainsGenericParameters;

	private static TestBedFixture Get(Type fixtureType)
	{
		// xUnit.net has created and initialized all declared fixtures before it runs the methods of a test class, so there is nothing
		// to wait for. If that ever changes, fail instead of blocking.
		var fixture = TestContext.Current.GetFixture(fixtureType);
		return fixture.IsCompletedSuccessfully && fixture.Result is TestBedFixture testBedFixture
			? testBedFixture
			: throw new TestPipelineException($"The fixture {fixtureType.Name} is not available yet.");
	}
}
