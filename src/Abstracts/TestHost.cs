using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Logging.Debug;
using Microsoft.Extensions.Logging.EventLog;
using Microsoft.Extensions.Logging.EventSource;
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
	/// Removes the defaults of a host that act on the whole process or machine, and nothing else. Call it before the
	/// registrations of the user, which may add them again.
	/// </summary>
	/// <param name="services">The services of the host.</param>
	/// <param name="lifetime">What takes the place of the default lifetime, or <see langword="null"/> for one that does nothing.</param>
	public static void Isolate(IServiceCollection services, IHostLifetime? lifetime = null)
	{
		// The default one handles Ctrl+C and SIGTERM, which would keep them from stopping the test run.
		foreach (var console in Find(typeof(IHostLifetime), typeof(ConsoleLifetime)))
		{
			// In its place, so that a lifetime the application has registered after it still wins.
			services[services.IndexOf(console)] = ServiceDescriptor.Singleton(lifetime ?? new NoLifetime());
		}
		// The fixture adds the test output.
		foreach (var provider in Find(typeof(ILoggerProvider), typeof(ConsoleLoggerProvider), typeof(DebugLoggerProvider), typeof(EventSourceLoggerProvider), typeof(EventLogLoggerProvider)))
		{
			services.Remove(provider);
		}

		ServiceDescriptor[] Find(Type serviceType, params Type[] implementations)
			=> [.. services.Where(service => service.ServiceType == serviceType && !service.IsKeyedService && implementations.Contains(service.ImplementationType))];
	}

	/// <summary>
	/// Stops the hosted services. Does nothing if the host is stopped or disposed already.
	/// </summary>
	/// <remarks>
	/// Also reports the exceptions that ended a <see cref="BackgroundService"/>. From version 11 the host does this itself,
	/// before that it only logs them, and no test is running at that point whose output could show them.
	/// </remarks>
	/// <param name="host">The host.</param>
	/// <param name="fixture">The type of the fixture, for messages.</param>
	/// <param name="stopsItself">
	/// Whether an application stops the host when a <see cref="BackgroundService"/> fails. The failure is then reported
	/// although the host has stopped, because the application was the only one to see it.
	/// </param>
	/// <exception cref="TimeoutException">A hosted service ignores that its time to stop is over.</exception>
	public static async ValueTask StopAsync(IHost host, Type fixture, bool stopsItself = false)
	{
		var isStopped = IsStoppedOrDisposed(host, out var isDisposed);
		if (isDisposed || (isStopped && !stopsItself))
		{
			return;
		}
		var options = host.Services.GetRequiredService<IOptions<HostOptions>>().Value;
		// Before the stop, because an application can dispose the container as soon as the host has stopped.
		var backgroundServices = options.BackgroundServiceExceptionBehavior == BackgroundServiceExceptionBehavior.StopHost
			? host.Services.GetServices<IHostedService>().OfType<BackgroundService>().ToArray()
			: [];
		List<Exception> failures = [];
		if (!isStopped)
		{
			try
			{
				await StopInTimeAsync(host, options.ShutdownTimeout, fixture);
			}
			catch (Exception exception)
			{
				failures.AddRange(exception is AggregateException several ? several.InnerExceptions : [exception]);
			}
		}
		failures.AddRange(backgroundServices
			.Where(service => service.ExecuteTask is { IsFaulted: true })
			.SelectMany(service => service.ExecuteTask!.Exception!.InnerExceptions)
			.Except(failures).ToArray());
		await Cleanup.RunAllAsync(failures.Select(failure => (Func<ValueTask>)(() => ValueTask.FromException(failure))));
	}

	private static bool IsStoppedOrDisposed(IHost host, out bool isDisposed)
	{
		isDisposed = false;
		try
		{
			return host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopped.IsCancellationRequested;
		}
		catch (ObjectDisposedException)
		{
			return isDisposed = true;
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
