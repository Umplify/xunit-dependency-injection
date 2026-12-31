using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Xunit.Microsoft.DependencyInjection.Abstracts;

/// <summary>
/// What a generic host needs to run inside a test process, whichever fixture builds it.
/// </summary>
internal static class TestHost
{
	/// <summary>How long a host may take to stop after <see cref="HostOptions.ShutdownTimeout"/> has expired.</summary>
	private static readonly TimeSpan GracePeriod = TimeSpan.FromSeconds(5);

	/// <summary>
	/// Removes the defaults of a host that act on the whole process or machine. Call it before the registrations of
	/// the user, which may add them again.
	/// </summary>
	public static void Isolate(IServiceCollection services)
	{
		// The default one handles Ctrl+C and SIGTERM, which would keep them from stopping the test run.
		services.RemoveAll<IHostLifetime>();
		services.AddSingleton<IHostLifetime, NoLifetime>();
		// The console, the debugger, event tracing and, on Windows, the event log. The fixture adds the test output.
		services.RemoveAll<ILoggerProvider>();
	}

	/// <summary>
	/// Stops the hosted services. Does nothing if a test has stopped or disposed the host already.
	/// </summary>
	/// <remarks>
	/// Also reports the exceptions that ended a <see cref="BackgroundService"/>. From version 11 the host does this itself,
	/// before that it only logs them, and no test is running at that point whose output could show them.
	/// </remarks>
	/// <exception cref="TimeoutException">A hosted service ignores that its time to stop is over.</exception>
	public static async ValueTask StopAsync(IHost host, Type fixture)
	{
		if (IsStoppedOrDisposed(host))
		{
			return;
		}
		var options = host.Services.GetRequiredService<IOptions<HostOptions>>().Value;
		List<Exception> failures = [];
		try
		{
			await StopInTimeAsync(host, options.ShutdownTimeout, fixture);
		}
		catch (Exception exception)
		{
			failures.AddRange(exception is AggregateException several ? several.InnerExceptions : [exception]);
		}
		if (options.BackgroundServiceExceptionBehavior == BackgroundServiceExceptionBehavior.StopHost)
		{
			failures.AddRange(host.Services.GetServices<IHostedService>().OfType<BackgroundService>()
				.Where(service => service.ExecuteTask is { IsFaulted: true })
				.SelectMany(service => service.ExecuteTask!.Exception!.InnerExceptions)
				.Except(failures).ToArray());
		}
		await Cleanup.RunAllAsync(failures.Select(failure => (Func<ValueTask>)(() => ValueTask.FromException(failure))));
	}

	private static bool IsStoppedOrDisposed(IHost host)
	{
		try
		{
			return host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopped.IsCancellationRequested;
		}
		catch (ObjectDisposedException)
		{
			return true;
		}
	}

	private static async Task StopInTimeAsync(IHost host, TimeSpan timeout, Type fixture)
	{
		// Not on this thread, because a hosted service can block it.
		var stopping = Task.Run(() => host.StopAsync());
		try
		{
			// When the timeout expires, the host only cancels a token, and then still waits for its services.
			await stopping.WaitAsync(timeout == Timeout.InfiniteTimeSpan ? timeout : timeout + GracePeriod);
		}
		catch (TimeoutException) when (!stopping.IsCompleted)
		{
			throw new TimeoutException(
				$"The host of {fixture.Name} did not stop. A hosted service is still stopping {GracePeriod.TotalSeconds} seconds after " +
				$"{nameof(HostOptions)}.{nameof(HostOptions.ShutdownTimeout)} ({timeout}) has expired. Its StopAsync must observe the cancellation token.");
		}
	}

	private sealed class NoLifetime : IHostLifetime
	{
		public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

		public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
	}
}
