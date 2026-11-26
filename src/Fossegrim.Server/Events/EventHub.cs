using Fossegrim.Contracts;
using Fossegrim.Core;
using Fossegrim.Core.Bots;
using Fossegrim.Server.Api;
using Microsoft.AspNetCore.SignalR;

namespace Fossegrim.Server.Events;

/// <summary>
/// Pushes the events of the bots to the clients. A connection only gets here with a valid device token;
/// <see cref="Context"/> identifies its device by the device ID.
/// </summary>
internal sealed class EventHub(EventConnections connections, BotService bots) : Hub<IEventClient>, IEventHub
{
	public const string Path = "/hubs/events";

	public override Task OnConnectedAsync()
	{
		connections.Open(Context);
		return Task.CompletedTask;
	}

	public override Task OnDisconnectedAsync(Exception? exception)
	{
		connections.Close(Context.ConnectionId);
		return Task.CompletedTask;
	}

	public Task JoinBot(Guid botId)
	{
		var connection = Connection();
		bots.Watch(botId, CurrentRequester(connection)).ValueOrHubError();
		connection.Join(botId);
		return Task.CompletedTask;
	}

	public Task LeaveBot(Guid botId)
	{
		Connection().Leave(botId);
		return Task.CompletedTask;
	}

	private EventConnection Connection() =>
		connections.Find(Context.ConnectionId) ?? throw new HubException("The connection is closing.");

	private Requester CurrentRequester(EventConnection connection)
	{
		if (connections.RequesterOf(connection) is { } requester)
			return requester;
		Context.Abort();
		throw new HubException("This device is no longer paired.");
	}
}
