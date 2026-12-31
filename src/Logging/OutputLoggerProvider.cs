namespace Xunit.Microsoft.DependencyInjection.Logging;

/// <summary>
/// Logger provider that creates <see cref="OutputLogger"/> instances writing to a shared
/// <see cref="ITestOutputHelper"/>.
/// </summary>
/// <remarks>
/// The provider supports external scopes, so a logger factory supplies it with the scopes of its loggers.
/// </remarks>
public class OutputLoggerProvider : ILoggerProvider, ISupportExternalScope
{
	private readonly ITestOutputHelper _testOutputHelper;
	private readonly bool _followCurrentTest;
	private readonly OutputLoggerOptions? _options;

	/// <summary>
	/// Creates a provider whose loggers write to <paramref name="testOutputHelper"/>.
	/// </summary>
	public OutputLoggerProvider(ITestOutputHelper testOutputHelper)
		: this(testOutputHelper, followCurrentTest: false)
	{
	}

	/// <summary>
	/// Used by <see cref="Abstracts.TestBedFixture"/>: when <paramref name="followCurrentTest"/> is true, loggers
	/// write to the output of the test running when they log, falling back to <paramref name="testOutputHelper"/>.
	/// </summary>
	internal OutputLoggerProvider(ITestOutputHelper testOutputHelper, bool followCurrentTest, OutputLoggerOptions? options = null)
	{
		_testOutputHelper = testOutputHelper;
		_followCurrentTest = followCurrentTest;
		_options = options?.Copy();
	}

	/// <summary>
	/// The scopes of the logger factory the provider was added to. Until then, or when the factory only
	/// sees a wrapper around this provider, the provider keeps its own.
	/// </summary>
	internal IExternalScopeProvider ScopeProvider { get; private set; } = new LoggerExternalScopeProvider();

	/// <summary>
	/// Creates a new <see cref="OutputLogger"/> for the specified category.
	/// </summary>
	public ILogger CreateLogger(string categoryName)
		=> new OutputLogger(categoryName, _testOutputHelper, _followCurrentTest, _options, this);

	void ISupportExternalScope.SetScopeProvider(IExternalScopeProvider scopeProvider)
		=> ScopeProvider = scopeProvider;

	/// <summary>
	/// Disposes the provider (no-op other than suppressing finalization).
	/// </summary>
	public void Dispose() => GC.SuppressFinalize(this);
}
