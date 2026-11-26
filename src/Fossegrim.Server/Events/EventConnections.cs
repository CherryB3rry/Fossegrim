using System.Collections.Concurrent;
using Fossegrim.Contracts;
using Fossegrim.Core;
using Fossegrim.Core.Bots;
using Fossegrim.Core.Devices;
using Fossegrim.Server.Api;
using Microsoft.AspNetCore.SignalR;

namespace Fossegrim.Server.Events;

/// <summary>All open hub connections. Hands the events of the bots to the connections that joined them.</summary>
internal sealed partial class EventConnections(
	IHubContext<EventHub, IEventClient> hub,
	PairedDevices devices,
	ILogger<EventConnections> logger) : IBotEventSink
{
	private readonly ConcurrentDictionary<string, EventConnection> open = new();

	public EventConnection? Find(string connectionId) => open.GetValueOrDefault(connectionId);

	/// <summary>Called when a client has connected.</summary>
	public void Open(HubCallerContext context)
	{
		var connection = new EventConnection(context, Guid.Parse(context.UserIdentifier!));
		open[connection.Id] = connection;
		_ = Task.Run(() => Run(connection));
	}

	/// <summary>Called when a connection is gone, whatever the reason.</summary>
	public void Close(string connectionId)
	{
		if (open.TryRemove(connectionId, out var connection))
			connection.Drop();
	}

	public void Publish(BotEvent change)
	{
		Func<IEventClient, Task> send = change switch
		{
			BotEvent.StateChanged(var state) => Message(state.ToEvent(), (client, message) => client.BotStateChanged(message)),
			BotEvent.SettingsChanged(var bot, var version, var configuration) => Message(
				new BotSettingsChanged(bot, version, configuration.ToContract()),
				(client, message) => client.SettingsChanged(message)),
			_ => throw new ArgumentOutOfRangeException(nameof(change), change, null),
		};
		foreach (var connection in open.Values)
			if (connection.HasJoined(change.BotId))
				connection.Send(change.Audience, send);

		// Created once for all connections.
		static Func<IEventClient, Task> Message<T>(T message, Func<IEventClient, T, Task> send) =>
			client => send(client, message);
	}

	private async Task Run(EventConnection connection)
	{
		try
		{
			await connection.RunAsync(
				hub.Clients.Client(connection.Id),
				() => devices.Find(connection.DeviceId)?.Role.ToRequesterRole());
		}
		catch (Exception e)
		{
			LogSendFailed(e);
			connection.Drop();
		}
	}

	[LoggerMessage(LogLevel.Error, "Events could not be sent to a client; its connection is closed")]
	private partial void LogSendFailed(Exception exception);
}
