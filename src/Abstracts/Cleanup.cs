using System.Runtime.ExceptionServices;

namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// Runs cleanup steps in order without letting a failing step skip the ones after it. A single failure is
/// rethrown as it was; several are combined into one <see cref="AggregateException"/>.
/// </summary>
internal static class Cleanup
{
	public static async ValueTask RunAllAsync(IEnumerable<Func<ValueTask>> steps)
	{
		List<Exception> failures = [];
		foreach (var step in steps)
		{
			try
			{
				await step();
			}
			catch (Exception exception)
			{
				failures.Add(exception);
			}
		}
		ThrowIfAny(failures);
	}

	public static void RunAll(IEnumerable<Action> steps)
	{
		List<Exception> failures = [];
		foreach (var step in steps)
		{
			try
			{
				step();
			}
			catch (Exception exception)
			{
				failures.Add(exception);
			}
		}
		ThrowIfAny(failures);
	}

	private static void ThrowIfAny(List<Exception> failures)
	{
		if (failures.Count == 1)
		{
			ExceptionDispatchInfo.Throw(failures[0]);
		}
		if (failures.Count > 1)
		{
			// Steps can themselves be made of steps, so keep the result flat.
			throw new AggregateException(failures).Flatten();
		}
	}
}
