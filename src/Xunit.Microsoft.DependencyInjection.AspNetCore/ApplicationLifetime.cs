using Microsoft.Extensions.Hosting;

namespace Xunit.Microsoft.DependencyInjection.AspNetCore;

/// <summary>
/// Coordinates the fixture with the <c>Program</c> of the application, which runs on a thread of its own at the same time.
/// Takes the place of the lifetime that handles Ctrl+C.
/// </summary>
internal sealed class ApplicationLifetime : IHostLifetime
{
	private static readonly AsyncLocal<bool> _isInApplication = new();

	private readonly TaskCompletionSource _mayStart = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly TaskCompletionSource _mayEnd = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private volatile bool _keepFromEnding;

	/// <summary>Whether the calling code is part of the <c>Program</c>, or was started by it.</summary>
	public static bool IsInApplication
	{
		get => _isInApplication.Value;
		set => _isInApplication.Value = value;
	}

	/// <summary>
	/// Until this is called, the <c>Program</c> waits after it has built its host. If it failed and disposed the host
	/// before the factory listens, the factory would report that the host is disposed, and not why.
	/// </summary>
	public void LetProgramStart() => _mayStart.TrySetResult();

	/// <summary>Makes a <c>Program</c> that is still waiting to start fail, because the fixture cannot use it.</summary>
	public void CancelProgram() => _mayStart.TrySetCanceled();

	/// <summary>Blocks the <c>Program</c>. The limit is only for applications that ask for the server too early.</summary>
	public void WaitUntilProgramMayStart() => _mayStart.Task.Wait(TimeSpan.FromSeconds(5));

	/// <summary>
	/// From now on, the <c>Program</c> waits after the application has stopped. It would dispose the container next, while
	/// tests or the cleanup of the fixture still use it.
	/// </summary>
	public void KeepProgramFromEnding() => _keepFromEnding = true;

	/// <summary>Lets the <c>Program</c> continue after its <c>Run</c> method.</summary>
	public void LetProgramEnd() => _mayEnd.TrySetResult();

	public Task WaitForStartAsync(CancellationToken cancellationToken) => _mayStart.Task.WaitAsync(cancellationToken);

	// The Program and the fixture both stop the host. Only the Program has to wait.
	public Task StopAsync(CancellationToken cancellationToken)
		=> _keepFromEnding && IsInApplication ? _mayEnd.Task : Task.CompletedTask;
}
