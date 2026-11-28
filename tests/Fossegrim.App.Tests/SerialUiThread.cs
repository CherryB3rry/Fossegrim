using System.Threading.Channels;

namespace Fossegrim.App.Tests;

/// <summary>One thread that runs one thing after the other, like the UI thread of the app.</summary>
internal sealed class SerialUiThread : IUiThread, IDisposable
{
	private readonly Channel<Action> work = Channel.CreateUnbounded<Action>();
	private readonly Thread thread;
	private long done;
	private TaskCompletionSource ran = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public SerialUiThread()
	{
		thread = new Thread(Loop) { IsBackground = true, Name = "Test UI" };
		thread.Start();
	}

	public void Post(Action action) => work.Writer.TryWrite(action);

	/// <summary>Whether the caller runs on this thread.</summary>
	public bool IsCurrent => Thread.CurrentThread == thread;

	/// <summary>How many things the thread has run to their end.</summary>
	public long Done => Interlocked.Read(ref done);

	/// <summary>Completes once the thread has run more than <paramref name="count"/> things to their end.</summary>
	public Task RunMoreThan(long count)
	{
		var signal = Volatile.Read(ref ran);
		return Done > count ? Task.CompletedTask : signal.Task;
	}

	public Task<T> Run<T>(Func<T> function)
	{
		if (IsCurrent)
			return Task.FromResult(function());
		var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
		Post(() =>
		{
			try
			{
				result.SetResult(function());
			}
			catch (Exception e)
			{
				result.SetException(e);
			}
		});
		return result.Task;
	}

	public async Task Run(Func<Task> action) => await await Run<Task>(action);

	public void Dispose() => work.Writer.TryComplete();

	private void Loop()
	{
		SynchronizationContext.SetSynchronizationContext(new Context(this));
		while (work.Reader.WaitToReadAsync().AsTask().GetAwaiter().GetResult())
			while (work.Reader.TryRead(out var action))
			{
				action();
				Interlocked.Increment(ref done);
				Interlocked.Exchange(ref ran, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).SetResult();
			}
	}

	/// <summary>Continuations of what runs on the thread come back to it, as they do on the UI thread.</summary>
	private sealed class Context(SerialUiThread thread) : SynchronizationContext
	{
		public override void Post(SendOrPostCallback d, object? state) => thread.Post(() => d(state));

		public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();
	}
}
