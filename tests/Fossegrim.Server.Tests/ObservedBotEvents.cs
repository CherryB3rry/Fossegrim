using System.Collections.Immutable;
using Fossegrim.Core.Bots;

namespace Fossegrim.Server.Tests;

/// <summary>Sees every event of the bots on its way from the core to the hub.</summary>
internal sealed class ObservedBotEvents : IBotEventSink
{
	private IBotEventSink? next;
	private ImmutableList<BotEvent> published = [];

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
		next!.Publish(change);
	}
}
