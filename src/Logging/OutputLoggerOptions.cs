using System.Globalization;

namespace Xunit.Microsoft.DependencyInjection.Logging;

/// <summary>
/// Options controlling how <see cref="OutputLogger"/> writes to test output. Override
/// <see cref="Abstracts.TestBedFixture.ConfigureOutputLogger"/> to set them for a fixture's built-in logger.
/// </summary>
public sealed class OutputLoggerOptions
{
	/// <summary>
	/// The minimum level written to test output. Defaults to <see cref="LogLevel.Trace"/>, which adds no
	/// restriction of its own; <see cref="LogLevel.None"/> disables output.
	/// </summary>
	/// <remarks>
	/// The logging filters of the container apply first, and their default minimum level is
	/// <see cref="LogLevel.Information"/>. To see <see cref="LogLevel.Debug"/> or <see cref="LogLevel.Trace"/>
	/// messages, also call <c>SetMinimumLevel</c> on the builder in the fixture's <c>AddLoggingProvider</c> override.
	/// </remarks>
	/// <exception cref="ArgumentOutOfRangeException">The value is not a defined <see cref="LogLevel"/>.</exception>
	public LogLevel MinimumLevel
	{
		get;
		set => field = Enum.IsDefined(value)
			? value
			: throw new ArgumentOutOfRangeException(nameof(MinimumLevel), value, "Not a defined log level.");
	} = LogLevel.Trace;

	/// <summary>Whether timestamps use UTC. Defaults to <see langword="false"/> (local time).</summary>
	public bool UseUtcTimestamp { get; set; }

	/// <summary>
	/// An optional <see cref="DateTime"/> format string, applied with <see cref="CultureInfo.InvariantCulture"/>.
	/// When <see langword="null"/> (the default), timestamps are written in the general format of the current culture.
	/// </summary>
	/// <exception cref="ArgumentException">The value is empty or is not a valid format string.</exception>
	public string? TimestampFormat
	{
		get;
		set
		{
			if (value is not null)
			{
				ValidateTimestampFormat(value);
			}
			field = value;
		}
	}

	/// <summary>
	/// Whether the active scopes are written with each message, outermost first, as
	/// <c>=&gt; scope</c> before the message. Defaults to <see langword="false"/>.
	/// </summary>
	public bool IncludeScopes { get; set; }

	/// <summary>Whether the category name is written. Defaults to <see langword="true"/>.</summary>
	public bool IncludeCategory { get; set; } = true;

	/// <summary>A private copy, so that later changes to the caller's instance affect no logger.</summary>
	internal OutputLoggerOptions Copy() => (OutputLoggerOptions)MemberwiseClone();

	// Checked here because a failure while logging is indistinguishable from writing after a test has
	// ended, which OutputLogger ignores.
	private static void ValidateTimestampFormat(string format)
	{
		var message = $"\"{format}\" is not a valid timestamp format.";
		if (format.Length == 0)
		{
			throw new ArgumentException($"{message} Use null for the default format.", nameof(TimestampFormat));
		}
		try
		{
			_ = DateTime.UtcNow.ToString(format, CultureInfo.InvariantCulture);
		}
		catch (FormatException exception)
		{
			throw new ArgumentException($"{message} {exception.Message}", nameof(TimestampFormat), exception);
		}
	}
}
