namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// Base class for test classes which use a fixture of type <typeparamref name="TFixture"/>.
/// Provides synchronous and asynchronous disposal semantics and a hook (<see cref="Clear"/>)
/// that derived classes can override to release managed resources created during tests.
/// </summary>
/// <typeparam name="TFixture">The fixture type shared across all tests in the class.</typeparam>
public class TestBed<TFixture>(ITestOutputHelper testOutputHelper, TFixture fixture) : IDisposable, IClassFixture<TFixture>, IAsyncDisposable
	where TFixture : class
{
	/// <summary>
	/// The <see cref="ITestOutputHelper"/> used to write diagnostic output during test execution.
	/// </summary>
	protected readonly ITestOutputHelper _testOutputHelper = testOutputHelper;

	/// <summary>
	/// The fixture instance supplied by xUnit for this test class.
	/// </summary>
	protected readonly TFixture _fixture = fixture;

	private bool _disposedValue;
	private bool _disposedAsync;

	/// <summary>
	/// Initializes the test bed with the output helper of the test that is being run, taken from
	/// <see cref="TestContext.Current"/>, so derived test classes only need to accept the fixture.
	/// </summary>
	/// <param name="fixture">The fixture instance supplied by xUnit for this test class.</param>
	/// <exception cref="InvalidOperationException">
	/// No test output helper is available, because the instance is not being created by xUnit.net for a test.
	/// </exception>
	protected TestBed(TFixture fixture)
		: this(GetCurrentTestOutputHelper(), fixture)
	{
	}

	private static ITestOutputHelper GetCurrentTestOutputHelper()
		=> TestContext.Current.TestOutputHelper
			?? throw new InvalidOperationException(
				$"No test output helper is available. Test classes using the single-argument {nameof(TestBed<>)} constructor " +
				"must be created by xUnit.net for a running test; otherwise use the constructor that takes an ITestOutputHelper.");

	/// <summary>
	/// Releases managed resources. Override to add custom cleanup logic. Unmanaged resources
	/// should be released only if added by derived classes.
	/// </summary>
	/// <param name="disposing">
	/// True when called from <see cref="DisposeAsync"/> or <see cref="Dispose()"/>; false when from a finalizer.
	/// </param>
	protected virtual void Dispose(bool disposing)
	{
		if (!_disposedValue)
		{
			if (disposing)
			{
				// Dispose managed state
				Clear();
			}
			_disposedValue = true;
		}
	}

	// Finalizer intentionally omitted. Add only if unmanaged resources are introduced.

	/// <summary>
	/// Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources.
	/// </summary>
	public void Dispose()
	{
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Asynchronously disposes resources. Calls <see cref="DisposeAsyncCore"/>, then <see cref="Dispose(bool)"/> and so
	/// <see cref="Clear"/>, once each. Every step runs even if an earlier one throws.
	/// </summary>
	/// <remarks>
	/// xUnit.net calls this after each test, and does not call <see cref="Dispose()"/> as well.
	/// If the fixture has replaced the hook with which <see cref="TestBedFixture"/> releases the service scopes of a
	/// test, this releases them as its last step.
	/// </remarks>
	public async ValueTask DisposeAsync()
	{
		if (!_disposedAsync)
		{
			await Cleanup.RunAllAsync([DisposeAsyncCore, DisposeSynchronously, ReleaseScopesOfTheTestAsync]);
			GC.SuppressFinalize(this);
			_disposedAsync = true;
		}
	}

	// xUnit.net calls only DisposeAsync on a class that has both, so the synchronous cleanup has to run from there.
	private ValueTask DisposeSynchronously()
	{
		Dispose(disposing: true);
		return default;
	}

	/// <summary>
	/// Normally the fixture releases the scopes of a test, once xUnit.net has disposed the test class. If a derived
	/// fixture has replaced the hook for that, this is the last chance to release them with the test.
	/// </summary>
	private ValueTask ReleaseScopesOfTheTestAsync()
	{
		var context = TestContext.Current;
		// A test can create and dispose other test beds itself, and still needs its scopes afterwards.
		var isTheTestClass = ReferenceEquals(context.TestClassInstance, this);
		return isTheTestClass && context.Test is { } test && _fixture is TestBedFixture { TestFinishedHookIsReplaced: true } fixture
			? fixture.ReleaseTestScopesAsync(test)
			: default;
	}

	/// <summary>
	/// Override to clear managed resources created by a derived test class. Runs once after each test, after
	/// <see cref="DisposeAsyncCore"/>. The services of the test can still be used.
	/// </summary>
	protected virtual void Clear() { }

	/// <summary>
	/// Override to implement asynchronous disposal of resources.
	/// Default implementation is a completed <see cref="ValueTask"/>.
	/// </summary>
	protected virtual ValueTask DisposeAsyncCore() => new();
}
