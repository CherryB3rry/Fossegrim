using Microsoft.Extensions.Time.Testing;

namespace Fossegrim.Server.Tests;

/// <summary>A fake clock that tells when something starts to wait on it.</summary>
internal sealed class TestClock(DateTimeOffset start) : FakeTimeProvider(start)
{
	private readonly Lock gate = new();
	private readonly List<(TimeSpan DueTime, TaskCompletionSource Started)> waiting = [];

	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		var timer = base.CreateTimer(callback, state, dueTime, period);
		lock (gate)
		{
			foreach (var waiter in waiting.Where(waiter => waiter.DueTime == dueTime))
				waiter.Started.TrySetResult();
			waiting.RemoveAll(waiter => waiter.DueTime == dueTime);
		}
		return timer;
	}

	/// <summary>Completes once a timer that is due after this time has been started after this call.</summary>
	public Task TimerStarts(TimeSpan dueTime)
	{
		var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		lock (gate)
			waiting.Add((dueTime, started));
		return started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
	}
}
