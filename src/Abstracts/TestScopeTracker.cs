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
	private readonly Dictionary<string, TestScopes> _scopesByTest = [];

	/// <summary>Identifies the test that is running, also when there is none.</summary>
	public static string CurrentTestId => TestContext.Current.Test?.UniqueID ?? NoTest;

	/// <summary>
	/// Takes ownership of <paramref name="scope"/> on behalf of the test that is running, if any.
	/// </summary>
	public void Track(AsyncServiceScope scope)
	{
		var testId = CurrentTestId;
		lock (_lock)
		{
			GetOrAddTest(testId).All.Add(scope);
		}
	}

	/// <summary>
	/// Returns the one scope that everything resolved for a test shares, creating it from
	/// <paramref name="root"/> on first use. A test that runs again after its scopes were disposed gets a new one.
	/// </summary>
	public AsyncServiceScope GetOrCreateSharedScope(string testId, ServiceProvider root)
	{
		lock (_lock)
		{
			var scopes = GetOrAddTest(testId);
			if (scopes.Shared is not { } shared)
			{
				scopes.Shared = shared = root.CreateAsyncScope();
				scopes.All.Add(shared);
			}
			return shared;
		}
	}

	/// <summary>
	/// Disposes the scopes of one test, newest first. Every scope is disposed even if another one fails.
	/// Does nothing if they have been disposed already.
	/// </summary>
	public ValueTask DisposeTestScopesAsync(string testId)
	{
		TestScopes? scopes;
		lock (_lock)
		{
			if (!_scopesByTest.Remove(testId, out scopes))
			{
				return default;
			}
		}
		return Cleanup.RunAllAsync(Enumerable.Reverse(scopes.All).Select(scope => (Func<ValueTask>)scope.DisposeAsync));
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
			List<AsyncServiceScope> scopes = [.. _scopesByTest.Values.SelectMany(testScopes => Enumerable.Reverse(testScopes.All))];
			_scopesByTest.Clear();
			return scopes;
		}
	}

	private TestScopes GetOrAddTest(string testId)
	{
		if (!_scopesByTest.TryGetValue(testId, out var scopes))
		{
			_scopesByTest.Add(testId, scopes = new());
		}
		return scopes;
	}

	private sealed class TestScopes
	{
		/// <summary>Every scope of the test, oldest first, including <see cref="Shared"/>.</summary>
		public List<AsyncServiceScope> All { get; } = [];

		public AsyncServiceScope? Shared { get; set; }
	}
}
