using System.Collections.Immutable;
using Fossegrim.Core.Bots;

namespace Fossegrim.Server.Tests;

/// <summary>Sees every event of the bots on its way from the core to the hub.</summary>
internal sealed class ObservedBotEvents : IBotEventSink
{
	private readonly Lock gate = new();
	private IBotEventSink? next;

	// Both guarded by the gate.
	private ImmutableList<BotEvent> published = [];
	private TaskCompletionSource nextPublished = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private readonly TaskCompletionSource held = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>While set, a bot that publishes an event waits until it is set, which a real sink never lets it do.</summary>
	public ManualResetEventSlim? Hold { get; set; }

	/// <summary>Completes once a bot waits for <see cref="Hold"/>.</summary>
	public Task Held => held.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

	/// <summary>Everything the bots published so far, in order.</summary>
	public IReadOnlyList<BotEvent> Published => published;

	/// <summary>Completes once the bot has published a change that leads past this version.</summary>
	public async Task Changed(Guid bot, long version)
	{
		while (true)
		{
			Task later;
			lock (gate)
			{
				if (published.Any(change => change.BotId == bot && change.Version > version))
					return;
				later = nextPublished.Task;
			}
			await later;
		}
	}

	/// <summary>Passes the events on to the sink of the server.</summary>
	public IBotEventSink Before(IBotEventSink sink)
	{
		next = sink;
		return this;
	}

	public void Publish(BotEvent change)
	{
		TaskCompletionSource announced;
		lock (gate)
		{
			published = published.Add(change);
			announced = nextPublished;
			nextPublished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		}
		announced.SetResult();
		if (Hold is { IsSet: false } hold)
		{
			held.TrySetResult();
			hold.Wait();
		}
		next!.Publish(change);
	}
}
