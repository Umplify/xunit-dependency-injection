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
	/// Stops the hosted services. Does nothing if a test has stopped the host already.
	/// </summary>
	/// <exception cref="TimeoutException">A hosted service ignores that its time to stop is over.</exception>
	public static async ValueTask StopAsync(IHost host, Type fixture)
	{
		if (host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopped.IsCancellationRequested)
		{
			return;
		}
		await Cleanup.RunAllAsync([() => StopInTimeAsync(host, fixture), () => ReportBackgroundFailuresAsync(host)]);
	}

	private static async ValueTask StopInTimeAsync(IHost host, Type fixture)
	{
		var timeout = host.Services.GetRequiredService<IOptions<HostOptions>>().Value.ShutdownTimeout;
		// Not on this thread: a hosted service can block it, and the caller may be waiting synchronously.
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

	/// <summary>
	/// Reports the exceptions that ended a <see cref="BackgroundService"/>. Up to .NET 10 the host only logs them, and
	/// no test is running at that point whose output could show them.
	/// </summary>
	private static ValueTask ReportBackgroundFailuresAsync(IHost host)
	{
#if !NET11_0_OR_GREATER
		if (host.Services.GetRequiredService<IOptions<HostOptions>>().Value.BackgroundServiceExceptionBehavior
			== BackgroundServiceExceptionBehavior.StopHost)
		{
			return Cleanup.RunAllAsync(host.Services.GetServices<IHostedService>().OfType<BackgroundService>()
				.Select(service => service.ExecuteTask)
				.Where(task => task is { IsFaulted: true })
				.Select(task => (Func<ValueTask>)(() => new(task!))));
		}
#endif
		return default;
	}

	private sealed class NoLifetime : IHostLifetime
	{
		public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

		public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
	}
}
