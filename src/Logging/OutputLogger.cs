using System.Globalization;
using System.Text;

namespace Xunit.Microsoft.DependencyInjection.Logging;

/// <summary>
/// An <see cref="ILogger"/> implementation that writes log messages to the xUnit <see cref="ITestOutputHelper"/>.
/// </summary>
/// <remarks>
/// Loggers created by <see cref="Abstracts.TestBedFixture"/> write to the output of the test that is
/// running when a message is logged (<see cref="TestContext.Current"/>), so a logger resolved from a
/// container built during an earlier test still reports to the current one. Loggers created through
/// the public constructors always write to the helper they were given.
/// <para>
/// Loggers created by the fixture also honour its <see cref="OutputLoggerOptions"/>; loggers created
/// through the public constructors use the default options.
/// </para>
/// </remarks>
public class OutputLogger : ILogger
{
	private readonly ITestOutputHelper _testOutputHelper;
	private readonly string _categoryName;
	private readonly bool _followCurrentTest;
	private readonly OutputLoggerOptions _options = DefaultOptions;
	private readonly OutputLoggerProvider? _provider;

	// Shared by loggers that were not given options, so it must never be changed.
	private static readonly OutputLoggerOptions DefaultOptions = new();

	/// <summary>
	/// Creates a logger that writes to <paramref name="testOutputHelper"/> under the given category name.
	/// </summary>
	public OutputLogger(string categoryName, ITestOutputHelper testOutputHelper)
		: this(categoryName, testOutputHelper, followCurrentTest: false)
	{
	}

	/// <summary>
	/// When <paramref name="followCurrentTest"/> is true, messages go to the output of the test running
	/// when they are logged, and <paramref name="testOutputHelper"/> is used only when no test is running.
	/// </summary>
	internal OutputLogger(string categoryName, ITestOutputHelper testOutputHelper, bool followCurrentTest)
	{
		_categoryName = categoryName;
		_testOutputHelper = testOutputHelper;
		_followCurrentTest = followCurrentTest;
	}

	/// <summary>
	/// Used by <see cref="OutputLoggerProvider"/>, which supplies the options and the scopes.
	/// </summary>
	internal OutputLogger(string categoryName, ITestOutputHelper testOutputHelper, bool followCurrentTest, OutputLoggerOptions? options, OutputLoggerProvider provider)
		: this(categoryName, testOutputHelper, followCurrentTest)
	{
		_options = options ?? DefaultOptions;
		_provider = provider;
	}

	/// <summary>
	/// Creates a logger with the default category name "Tests".
	/// </summary>
	public OutputLogger(ITestOutputHelper testOutputHelper)
		: this("Tests", testOutputHelper)
	{
	}

	/// <summary>
	/// Begins a logical operation scope. The scope is recorded only by a logger created by a fixture whose
	/// options set <see cref="OutputLoggerOptions.IncludeScopes"/>; otherwise the returned disposable does nothing.
	/// </summary>
	public IDisposable? BeginScope<TState>(TState state) where TState : notnull
		=> _options.IncludeScopes && _provider is not null
			? _provider.ScopeProvider.Push(state)
			: new NoOpDisposable();

	/// <summary>
	/// Returns whether a message of the given level is written: it must not be below
	/// <see cref="OutputLoggerOptions.MinimumLevel"/>, and <see cref="LogLevel.None"/> is never written.
	/// </summary>
	public bool IsEnabled(LogLevel logLevel)
		=> logLevel != LogLevel.None && logLevel >= _options.MinimumLevel;

	/// <summary>
	/// Writes one line with the message, followed by the full <paramref name="exception"/>, if there is one.
	/// Nothing is written, and no error is raised, when the test output is no longer available.
	/// </summary>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception, string> formatter)
	{
		if (!IsEnabled(logLevel))
		{
			return;
		}
		var testOutputHelper = _followCurrentTest
			? TestContext.Current.TestOutputHelper ?? _testOutputHelper
			: _testOutputHelper;
		try
		{
			object? message = exception is not null ? formatter(state, exception) : state;
			var category = _options.IncludeCategory ? $" - Category: {_categoryName}" : string.Empty;
			// Formatters leave the exception out and expect the logger to write it. One write keeps the two together.
			var details = exception is not null ? $"{Environment.NewLine}{exception}" : string.Empty;
			testOutputHelper.WriteLine($"{logLevel}{category}{FormatScopes()} : {message} :: {FormatTimestamp()}{details}");
		}
		catch
		{
			//Ignore
		}
	}

	private string FormatScopes()
	{
		if (!_options.IncludeScopes || _provider is null)
		{
			return string.Empty;
		}
		var scopes = new StringBuilder();
		_provider.ScopeProvider.ForEachScope(static (scope, builder) => builder.Append(" => ").Append(scope), scopes);
		return scopes.ToString();
	}

	private string FormatTimestamp()
	{
		var now = _options.UseUtcTimestamp ? DateTime.UtcNow : DateTime.Now;
		return _options.TimestampFormat is { } format
			? now.ToString(format, CultureInfo.InvariantCulture)
			: now.ToString(CultureInfo.CurrentCulture);
	}
}
