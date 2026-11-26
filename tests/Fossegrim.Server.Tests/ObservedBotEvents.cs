using System.Collections.Immutable;
using Fossegrim.Core.Bots;

namespace Fossegrim.Server.Tests;

/// <summary>Sees every event of the bots on its way from the core to the hub.</summary>
internal sealed class ObservedBotEvents : IBotEventSink
{
	private IBotEventSink? next;
	private ImmutableList<BotEvent> published = [];

	private readonly TaskCompletionSource held = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>While set, a bot that publishes an event waits until it is set, which a real sink never lets it do.</summary>
	public ManualResetEventSlim? Hold { get; set; }

	/// <summary>Completes once a bot waits for <see cref="Hold"/>.</summary>
	public Task Held => held.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

	/// <summary>Everything the bots published so far, in order.</summary>
	public IReadOnlyList<BotEvent> Published => published;

	/// <summary>Passes the events on to the sink of the server.</summary>
	public IBotEventSink Before(IBotEventSink sink)
	{
		next = sink;
		return this;
	}

	public void Publish(BotEvent change)
	{
		ImmutableInterlocked.Update(ref published, all => all.Add(change));
		if (Hold is { IsSet: false } hold)
		{
			held.TrySetResult();
			hold.Wait();
		}
		next!.Publish(change);
	}
}
