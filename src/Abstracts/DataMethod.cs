using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// The method that <see cref="ServiceDataAttribute"/> names: finds it, calls it with services, and reads its rows.
/// </summary>
internal sealed class DataMethod
{
	private const BindingFlags StaticOrNot =
		BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	private static readonly MethodInfo BoxRowsMethod =
		typeof(DataMethod).GetMethod(nameof(BoxRowsAsync), BindingFlags.Static | BindingFlags.NonPublic)!;

	private readonly IXunitTestClass _testClass;
	private readonly MethodInfo _method;
	private readonly string _name;

	private DataMethod(IXunitTestClass testClass, MethodInfo method)
	{
		_testClass = testClass;
		_method = method;
		_name = $"data method {testClass.Class.Name}.{method.Name}";
	}

	/// <summary>
	/// Finds the method in the test class, or else in the nearest base class that has it.
	/// </summary>
	/// <param name="testClass">The test class.</param>
	/// <param name="methodName">The name of the method.</param>
	/// <param name="arguments">The arguments for its first parameters.</param>
	/// <param name="user">What an error starts with, to say who asks for the method.</param>
	public static DataMethod Find(IXunitTestClass testClass, string methodName, object?[] arguments, string user)
	{
		List<MethodInfo> rejected = [];
		var className = testClass.Class.Name;
		for (var type = testClass.Class; type is not null; type = type.BaseType)
		{
			var methods = type.GetMethods(StaticOrNot).Where(method => method.Name == methodName).ToArray();
			var usable = methods.Where(method => method.IsStatic && !method.IsGenericMethod && Accepts(method, arguments)).ToArray();
			if (usable is [var found])
			{
				return new(testClass, found);
			}
			if (usable.Length > 1)
			{
				throw new InvalidOperationException(
					$"{user}: {className} has {usable.Length} static methods named {methodName} that take the given arguments " +
					$"({DescribeTypes(arguments)}). Give the data method a name of its own.");
			}
			rejected.AddRange(methods);
		}

		throw new InvalidOperationException(
			rejected.Count == 0 ? $"{user}: {className} has no method named '{methodName}'. Use nameof to refer to the data method."
			: rejected.All(method => !method.IsStatic) ? $"{user}: the data method {className}.{methodName} must be static."
			: rejected.All(method => method.IsGenericMethod) ? $"{user}: the data method {className}.{methodName} must not be generic."
			: $"{user}: the data method {className}.{methodName} does not take the given arguments ({DescribeTypes(arguments)}). " +
				"They are for its first parameters and must have exactly their types; the other parameters are injected.");
	}

	private static bool Accepts(MethodInfo method, object?[] arguments)
	{
		var parameters = method.GetParameters();
		return arguments.Length <= parameters.Length
			&& arguments.Zip(parameters, (argument, parameter) => argument is null
				? !parameter.ParameterType.IsValueType || Nullable.GetUnderlyingType(parameter.ParameterType) is not null
				: parameter.ParameterType.IsInstanceOfType(argument)).All(isAccepted => isAccepted);
	}

	private static string DescribeTypes(object?[] arguments)
		=> string.Join(", ", arguments.Select(argument => argument?.GetType().Name ?? "null"));

	/// <summary>Calls the method and reads all rows it returns.</summary>
	/// <param name="testMethod">The theory. Services come from a scope that is released once it has finished.</param>
	/// <param name="arguments">The arguments for the first parameters. The others are injected.</param>
	/// <param name="convertRow">Converts a row. Throws <see cref="ArgumentException"/> if it is not one.</param>
	public async ValueTask<IReadOnlyCollection<ITheoryDataRow>> GetRowsAsync(
		ITestMethod testMethod, object?[] arguments, Func<object, ITheoryDataRow> convertRow)
	{
		object?[] completed = [.. arguments, .. await InjectAsync(testMethod, _method.GetParameters()[arguments.Length..])];
		// Unwrapped, so that a failure looks as if xUnit.net had called the method, also if the method skips the theory.
		var result = _method.Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, completed, culture: null);

		List<ITheoryDataRow> rows = [];
		await foreach (var row in ReadAsync(await UnwrapTaskAsync(result)).WithCancellation(TestContext.Current.CancellationToken))
		{
			// As in MemberData, null is not a row.
			if (row is not null)
			{
				rows.Add(Convert(row));
			}
		}
		return rows;

		ITheoryDataRow Convert(object row)
		{
			try
			{
				return convertRow(row);
			}
			catch (ArgumentException exception)
			{
				throw new InvalidOperationException($"The {_name} returned an invalid row. {exception.Message}", exception);
			}
		}
	}

	private async ValueTask<object?[]> InjectAsync(ITestMethod testMethod, ParameterInfo[] parameters)
	{
		var values = new object?[parameters.Length];
		List<int> remaining = [];
		for (var index = 0; index < parameters.Length; index++)
		{
			// Fixtures first, as in a constructor.
			values[index] = await TestContext.Current.GetFixture(parameters[index].ParameterType);
			if (values[index] is null)
			{
				remaining.Add(index);
			}
		}
		if (remaining.Count == 0)
		{
			return values;
		}

		var (fixture, reasonForNoFixture) = await TestFixtures.SelectAsync(_testClass);
		var services = fixture?.CreateTheoryScope(testMethod);
		var registrations = services?.GetRequiredService<IServiceProviderIsKeyedService>();
		List<ParameterInfo> missing = [];
		foreach (var index in remaining)
		{
			var parameter = parameters[index];
			var defaultValue = GetDefaultValue(parameter);
			if (registrations is not null && InjectedParameter.IsRegistered(registrations, parameter))
			{
				values[index] = InjectedParameter.Resolve(
					services!, parameter, fixture!, "parameter", $"the {_name}", parameter.HasDefaultValue, defaultValue);
			}
			else if (parameter.HasDefaultValue)
			{
				values[index] = defaultValue;
			}
			else
			{
				missing.Add(parameter);
			}
		}
		return missing.Count == 0
			? values
			: throw new InvalidOperationException(
				$"The {_name} has parameters without a value: " +
				$"{string.Join(", ", missing.Select(parameter => $"{parameter.ParameterType.Name} {parameter.Name}"))}. " +
				InjectedParameter.Explain(_testClass.Class, missing, fixture, reasonForNoFixture));
	}

	private static object? GetDefaultValue(ParameterInfo parameter)
	{
		var value = parameter.HasDefaultValue ? parameter.DefaultValue : null;
		// For a nullable enum, reflection returns the number behind the value, which Invoke does not accept.
		return value is not null && Nullable.GetUnderlyingType(parameter.ParameterType) is { IsEnum: true } enumType
			? Enum.ToObject(enumType, value)
			: value;
	}

	/// <summary>Waits for a task, if <paramref name="result"/> is one, and returns what it returned.</summary>
	private static async ValueTask<object?> UnwrapTaskAsync(object? result)
	{
		if (result?.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(ValueTask<>))
		{
			result = type.GetMethod(nameof(ValueTask<>.AsTask))!.Invoke(result, null);
		}
		if (result is not Task task)
		{
			return result;
		}
		await task;
		return task.GetType().GetProperty(nameof(Task<>.Result))?.GetValue(task);
	}

	private IAsyncEnumerable<object?> ReadAsync(object? result)
	{
		if (result is null)
		{
			throw new InvalidOperationException($"The {_name} returned null.");
		}

		var asyncSequence = result.GetType().GetInterfaces()
			.FirstOrDefault(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IAsyncEnumerable<>));
		if (asyncSequence is not null)
		{
			// Not a cast to IAsyncEnumerable<object>, because that does not work for value tuples.
			return (IAsyncEnumerable<object?>)BoxRowsMethod.MakeGenericMethod(asyncSequence.GenericTypeArguments).Invoke(null, [result, default(CancellationToken)])!;
		}
		return result is IEnumerable sequence
			? sequence.Cast<object?>().ToAsyncEnumerable()
			: throw new InvalidOperationException(
				$"The {_name} must return a sequence of rows: an IEnumerable<T> or IAsyncEnumerable<T>, or a Task or ValueTask " +
				$"with one. A row is an object[], a TheoryDataRow or a tuple. It returned {result.GetType().Name}.");
	}

	private static async IAsyncEnumerable<object?> BoxRowsAsync<T>(
		IAsyncEnumerable<T> rows, [EnumeratorCancellation] CancellationToken cancellationToken)
	{
		await foreach (var row in rows.WithCancellation(cancellationToken))
		{
			yield return row;
		}
	}
}
