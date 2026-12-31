namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// Owns the service scopes a fixture creates on behalf of tests: each one is released when its test
/// finishes, or with the fixture if it was created outside a test. Safe to use from tests running in parallel.
/// </summary>
internal sealed class TestScopeTracker
{
	/// <summary>The key for scopes created while no test was running. Test unique IDs are never empty.</summary>
	private const string NoTest = "";

	private readonly Lock _lock = new();
	private readonly Dictionary<string, List<AsyncServiceScope>> _scopesByTest = [];

	/// <summary>
	/// Takes ownership of <paramref name="scope"/> on behalf of the test that is running, if any.
	/// </summary>
	public void Track(AsyncServiceScope scope)
	{
		var testId = TestContext.Current.Test?.UniqueID ?? NoTest;
		lock (_lock)
		{
			if (!_scopesByTest.TryGetValue(testId, out var scopes))
			{
				_scopesByTest.Add(testId, scopes = []);
			}
			scopes.Add(scope);
		}
	}

	/// <summary>
	/// Disposes the scopes of one test, newest first. Every scope is disposed even if another one fails.
	/// </summary>
	public ValueTask DisposeTestScopesAsync(string testId)
	{
		List<AsyncServiceScope>? scopes;
		lock (_lock)
		{
			if (!_scopesByTest.Remove(testId, out scopes))
			{
				return default;
			}
		}
		return Cleanup.RunAllAsync(Enumerable.Reverse(scopes).Select(scope => (Func<ValueTask>)scope.DisposeAsync));
	}

	/// <summary>
	/// Disposes every remaining scope. Every scope is disposed even if another one fails.
	/// </summary>
	public ValueTask DisposeAllAsync()
		=> Cleanup.RunAllAsync(TakeAll().Select(scope => (Func<ValueTask>)scope.DisposeAsync));

	/// <summary>
	/// Synchronous counterpart of <see cref="DisposeAllAsync"/>. As in any container, a service that only
	/// implements <see cref="IAsyncDisposable"/> is reported as an error here.
	/// </summary>
	public void DisposeAll()
		=> Cleanup.RunAll(TakeAll().Select(scope => (Action)scope.Dispose));

	private List<AsyncServiceScope> TakeAll()
	{
		lock (_lock)
		{
			List<AsyncServiceScope> scopes = [.. _scopesByTest.Values.SelectMany(testScopes => Enumerable.Reverse(testScopes))];
			_scopesByTest.Clear();
			return scopes;
		}
	}
}
