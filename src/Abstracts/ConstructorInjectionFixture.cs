using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Xunit.v3;

namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// The assembly fixture behind <see cref="EnableConstructorInjectionAttribute"/>. xUnit.net creates it before any test
/// class, which turns constructor injection on.
/// </summary>
/// <remarks>
/// It also releases the scopes of the tests. <see cref="TestBedFixture"/> would do that too, but a derived fixture can
/// replace the notification it relies on. Nobody can replace this one.
/// </remarks>
internal sealed class ConstructorInjectionFixture : INotifyTestLifecycleAsync, INotifyTestCaseLifecycleAsync
{
	private static volatile bool _isOn;

	// The fixtures that have created scopes for a running test case. They report themselves, because asking xUnit.net for
	// a fixture can create it. The keys are weak, so that nothing is kept alive if a custom runner sends none of the
	// notifications below.
	private static readonly ConditionalWeakTable<ITestCase, ConcurrentDictionary<TestScopeTracker, bool>> Trackers = [];

	public ConstructorInjectionFixture()
	{
		TestClassActivator.Install();
		_isOn = true;
	}

	/// <summary>Called when a fixture creates the first scope for a test. Does nothing if constructor injection is off.</summary>
	public static void Remember(ITestCase testCase, TestScopeTracker tracker)
	{
		if (_isOn)
		{
			Trackers.GetValue(testCase, _ => []).TryAdd(tracker, true);
		}
	}

	public ValueTask OnTestStartingAsync(IXunitTest test) => default;

	/// <summary>
	/// Releases the scopes of a test with injected constructor parameters. Other tests are left to their fixture for now:
	/// xUnit.net calls this before the fixture's own notification, which may still need the services of the test.
	/// </summary>
	public ValueTask OnTestFinishedAsync(IXunitTest test)
		=> Trackers.TryGetValue(test.TestCase, out var trackers)
			? Cleanup.RunAllAsync(trackers.Keys
				.Where(tracker => tracker.IsInjected(test))
				.Select(tracker => (Func<ValueTask>)(() => tracker.DisposeTestScopesAsync(test))))
			: default;

	public ValueTask OnTestCaseStartingAsync(IXunitTestCase testCase) => default;

	/// <summary>
	/// Releases what is left, because a derived fixture has replaced its notification, or because the test ran without
	/// any, as those of Xunit.StaFact do.
	/// </summary>
	public ValueTask OnTestCaseFinishedAsync(IXunitTestCase testCase)
	{
		if (!Trackers.TryGetValue(testCase, out var trackers))
		{
			return default;
		}
		Trackers.Remove(testCase);
		return Cleanup.RunAllAsync(trackers.Keys.Select(tracker => (Func<ValueTask>)(() => tracker.DisposeTestCaseScopesAsync(testCase))));
	}
}
