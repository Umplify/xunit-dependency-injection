namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// Owns the service scopes a fixture creates on behalf of tests: each one is released when its test
/// finishes, or with the fixture if it was created outside a test. The scopes behind the rows of a theory belong to its
/// test method instead. Safe to use from tests running in parallel.
/// </summary>
internal sealed class TestScopeTracker
{
	/// <summary>The key for scopes created while no test was running.</summary>
	private static readonly object NoTest = new();

	private readonly Lock _lock = new();

	// Not by unique ID: xUnit.net gives identical theory rows the same one, and they can run at the same time.
	private readonly Dictionary<object, TestScopes> _scopesByTest = new(ReferenceEqualityComparer.Instance);

	/// <summary>
	/// Stands for the test that is running, also when there is none. For a test it is the <see cref="ITest"/> that
	/// xUnit.net passes to the test lifecycle notifications as well.
	/// </summary>
	public static object CurrentTest => TestContext.Current.Test ?? NoTest;

	/// <summary>
	/// Takes ownership of <paramref name="scope"/> on behalf of the test that is running, if any.
	/// </summary>
	public void Track(AsyncServiceScope scope) => Track(scope, CurrentTest);

	/// <summary>
	/// Takes ownership of <paramref name="scope"/> on behalf of <paramref name="owner"/>, whose scopes are then released by
	/// <see cref="DisposeTestScopesAsync"/>, as those of a test are.
	/// </summary>
	public void Track(AsyncServiceScope scope, object owner)
	{
		lock (_lock)
		{
			GetOrAddTest(owner).All.Add(scope);
		}
	}

	/// <summary>
	/// Returns the one scope that everything resolved for a test shares, creating it from
	/// <paramref name="root"/> on first use. A test that runs again after its scopes were disposed gets a new one.
	/// </summary>
	public AsyncServiceScope GetOrCreateSharedScope(object test, ServiceProvider root)
	{
		lock (_lock)
		{
			var scopes = GetOrAddTest(test);
			if (scopes.Shared is not { } shared)
			{
				scopes.Shared = shared = root.CreateAsyncScope();
				scopes.All.Add(shared);
			}
			return shared;
		}
	}

	/// <summary>
	/// Creates a new scope for everything resolved for a test from now on, because constructor parameters are injected.
	/// If the test has a scope already, that one is still released with the test, but no longer used.
	/// </summary>
	public AsyncServiceScope StartSharedScope(object test, ServiceProvider root)
	{
		lock (_lock)
		{
			var scopes = GetOrAddTest(test);
			scopes.IsInjected = true;
			scopes.Shared = null;
			return GetOrCreateSharedScope(test, root);
		}
	}

	/// <summary>
	/// Returns the scope that everything resolved for a test shares, or <see langword="null"/> if it does not exist.
	/// </summary>
	public AsyncServiceScope? FindSharedScope(object test)
	{
		lock (_lock)
		{
			return _scopesByTest.GetValueOrDefault(test)?.Shared;
		}
	}

	/// <summary>
	/// Whether a test has scopes and one of them supplied constructor parameters.
	/// </summary>
	public bool IsInjected(object test)
	{
		lock (_lock)
		{
			return _scopesByTest.GetValueOrDefault(test) is { IsInjected: true };
		}
	}

	/// <summary>
	/// Disposes the scopes of one test, newest first. Every scope is disposed even if another one fails.
	/// Does nothing if they have been disposed already.
	/// </summary>
	public ValueTask DisposeTestScopesAsync(object test)
	{
		TestScopes? scopes;
		lock (_lock)
		{
			if (!_scopesByTest.Remove(test, out scopes))
			{
				return default;
			}
		}
		return Cleanup.RunAllAsync(Enumerable.Reverse(scopes.All).Select(scope => (Func<ValueTask>)scope.DisposeAsync));
	}

	/// <summary>
	/// Does the same as <see cref="DisposeTestScopesAsync"/> for every test of a test case.
	/// </summary>
	public ValueTask DisposeTestCaseScopesAsync(ITestCase testCase)
	{
		ITest[] tests;
		lock (_lock)
		{
			tests = [.. _scopesByTest.Keys.OfType<ITest>().Where(test => ReferenceEquals(test.TestCase, testCase))];
		}
		return Cleanup.RunAllAsync(tests.Select(test => (Func<ValueTask>)(() => DisposeTestScopesAsync(test))));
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

	private TestScopes GetOrAddTest(object test)
	{
		if (!_scopesByTest.TryGetValue(test, out var scopes))
		{
			_scopesByTest.Add(test, scopes = new());
			if (test is ITest { TestCase: var testCase })
			{
				ConstructorInjectionFixture.Remember(testCase, this);
			}
		}
		return scopes;
	}

	private sealed class TestScopes
	{
		/// <summary>Every scope of the test, oldest first, including <see cref="Shared"/>.</summary>
		public List<AsyncServiceScope> All { get; } = [];

		public AsyncServiceScope? Shared { get; set; }

		/// <summary>Whether constructor parameters were injected.</summary>
		public bool IsInjected { get; set; }
	}
}
