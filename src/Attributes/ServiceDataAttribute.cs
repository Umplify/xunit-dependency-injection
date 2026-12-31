using System.Reflection;
using Xunit.Microsoft.DependencyInjection.Abstracts;
using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Attributes;

/// <summary>
/// Supplies the rows of a theory from a static method of the test class whose parameters are services, resolved from the
/// <see cref="TestBedFixture"/> of the test class.
/// </summary>
/// <remarks>
/// <para>
/// The method can have any accessibility and can be inherited from a base class. It returns the rows as
/// <see cref="IEnumerable{T}"/> or <see cref="IAsyncEnumerable{T}"/>, or as a <see cref="Task{TResult}"/> or
/// <see cref="ValueTask{TResult}"/> with one of them. A row is an <c>object[]</c>, a <c>TheoryDataRow</c> or a tuple.
/// </para>
/// <para>
/// Its first parameters get <see cref="Arguments"/>. Each other parameter gets the fixture of its type, or else the
/// service, which can be keyed with <see cref="FromKeyedServicesAttribute"/> or <see cref="FromKeyedServiceAttribute"/>,
/// or else its default value. The services come from the same fixture as with
/// <see cref="EnableConstructorInjectionAttribute"/>, which this attribute does not need.
/// </para>
/// <para>
/// The services belong to a scope of their own, which is released when all tests of the theory have finished, so rows can
/// contain services. It is not the scope of a test.
/// </para>
/// <para>
/// There are no fixtures before the run, so the rows are read when the theory runs. Until then the whole theory, with the
/// rows of its other data attributes, is listed as a single test.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class ServiceDataAttribute : DataAttribute
{
	/// <summary>
	/// Initializes the attribute.
	/// </summary>
	/// <param name="methodName">The name of the method that returns the rows. Use <see langword="nameof"/>.</param>
	/// <param name="arguments">Constant arguments for the first parameters of the method, of exactly their types.</param>
	public ServiceDataAttribute(string methodName, params object?[]? arguments)
	{
		MethodName = methodName ?? throw new ArgumentNullException(nameof(methodName));
		// The compiler passes a single null as the array.
		Arguments = arguments ?? [null];
	}

	/// <summary>
	/// Gets the name of the method that returns the rows.
	/// </summary>
	public string MethodName { get; }

	/// <summary>
	/// Gets the arguments for the first parameters of the method.
	/// </summary>
	public object?[] Arguments { get; }

	/// <summary>
	/// Returns <see langword="false"/>, because the rows need a fixture, and there is none before the run.
	/// </summary>
	public override bool SupportsDiscoveryEnumeration() => false;

	/// <inheritdoc />
	/// <exception cref="InvalidOperationException">
	/// The method cannot be found or called, or does not return rows, or xUnit.net is not running a theory.
	/// </exception>
	public override async ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetData(MethodInfo testMethod, DisposalTracker disposalTracker)
	{
		ArgumentNullException.ThrowIfNull(testMethod);

		// The disposal tracker is of no use for the scope: xUnit.net empties it after the whole run, when the fixtures are gone.
		if (TestContext.Current is not { TestMethod: { } runningMethod, TestClass: IXunitTestClass testClass })
		{
			throw new InvalidOperationException(
				$"[ServiceData] on {testMethod.ReflectedType?.Name}.{testMethod.Name}: the rows can only be read while xUnit.net runs " +
				"the theory, because there are no fixtures before that.");
		}
		return await DataMethod
			.Find(testClass, MethodName, Arguments, user: $"[ServiceData] on {testClass.Class.Name}.{testMethod.Name}")
			.GetRowsAsync(runningMethod, Arguments, ConvertDataRow);
	}
}
