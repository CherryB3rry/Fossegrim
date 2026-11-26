using System.Collections.Immutable;
using System.Threading.Channels;
using Fossegrim.Contracts;
using Fossegrim.Core;
using Microsoft.AspNetCore.SignalR;

namespace Fossegrim.Server.Events;

/// <summary>
/// One open hub connection of a paired device: the bots it has joined, and the events that are still to be sent to it.
/// Each connection is sent to on its own, so that a client that does not read holds up nobody else.
/// </summary>
internal sealed class EventConnection(HubCallerContext context, Guid deviceId)
{
	/// <summary>A client that falls this far behind is dropped. It connects again and loads the state anew.</summary>
	public const int Backlog = 100;

	private readonly Channel<Delivery> outbox = Channel.CreateBounded<Delivery>(
		new BoundedChannelOptions(Backlog) { SingleReader = true });

	private ImmutableHashSet<Guid> bots = [];
	private volatile bool dropped;

	public string Id => context.ConnectionId;

	public Guid DeviceId => deviceId;

	public void Join(Guid botId) => ImmutableInterlocked.Update(ref bots, joined => joined.Add(botId));

	public void Leave(Guid botId) => ImmutableInterlocked.Update(ref bots, joined => joined.Remove(botId));

	public bool HasJoined(Guid botId) => bots.Contains(botId);

	/// <summary>Never waits. Whether the device may receive it is checked right before it is sent.</summary>
	public void Send(RequesterRole audience, Func<IEventClient, Task> send)
	{
		if (!outbox.Writer.TryWrite(new Delivery(audience, send)))
			Drop();
	}

	/// <summary>Closes the connection. Nothing more is sent to it.</summary>
	public void Drop()
	{
		dropped = true;
		outbox.Writer.TryComplete();
		context.Abort();
	}

	/// <summary>Sends until the connection is dropped.</summary>
	/// <param name="currentRequester">The device as it is now; <c>null</c> when it is no longer paired.</param>
	public async Task RunAsync(IEventClient client, Func<Requester?> currentRequester)
	{
		await foreach (var (audience, send) in outbox.Reader.ReadAllAsync())
		{
			if (dropped)
				return;
			// The role is not taken from the time the connection was opened, because it may have changed since.
			if (currentRequester() is not { } requester)
			{
				Drop();
				return;
			}
			if (requester.IsAtLeast(audience))
				await send(client);
		}
	}

	private sealed record Delivery(RequesterRole Audience, Func<IEventClient, Task> Send);
}
