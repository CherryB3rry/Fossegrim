using Fossegrim.Contracts;
using Fossegrim.Core;
using Fossegrim.Core.Bots;
using Fossegrim.Core.Devices;
using Fossegrim.Server.Api;
using Microsoft.AspNetCore.SignalR;

namespace Fossegrim.Server.Events;

/// <summary>
/// Pushes the events of the bots to the clients. A connection only gets here with a valid device token;
/// <see cref="Context"/> identifies its device by the device ID.
/// </summary>
internal sealed class EventHub(EventConnections connections, PairedDevices devices, BotService bots)
	: Hub<IEventClient>, IEventHub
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
		// Who may follow a bot may read its state.
		bots.State(botId, CurrentRequester()).ValueOrHubError();
		Connection().Join(botId);
		return Task.CompletedTask;
	}

	public Task LeaveBot(Guid botId)
	{
		Connection().Leave(botId);
		return Task.CompletedTask;
	}

	private EventConnection Connection() =>
		connections.Find(Context.ConnectionId) ?? throw new HubException("The connection is closing.");

	/// <summary>The device as it is now, not as it was when the connection was opened.</summary>
	private Requester CurrentRequester()
	{
		if (devices.Find(Connection().DeviceId) is { } device)
			return device.ToRequester();
		Context.Abort();
		throw new HubException("This device is no longer paired.");
	}
}
