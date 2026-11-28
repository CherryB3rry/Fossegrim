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
	IHostApplicationLifetime lifetime,
	ILogger<EventConnections> logger) : IBotEventSink, IDeviceEventSink
{
	private readonly ConcurrentDictionary<string, EventConnection> open = new();

	public EventConnection? Find(string connectionId) => open.GetValueOrDefault(connectionId);

	/// <summary>
	/// The device of the connection as it is now, not as it was when the connection was opened;
	/// <c>null</c> when it is no longer paired.
	/// </summary>
	public Requester? RequesterOf(EventConnection connection) => devices.Find(connection.DeviceId)?.ToRequester();

	/// <summary>Called when a client has connected.</summary>
	public void Open(HubCallerContext context)
	{
		var connection = new EventConnection(context, Guid.Parse(context.UserIdentifier!));
		open[connection.Id] = connection;
		// The device may have been revoked after its token was checked, but before the connection was known here. A
		// server that stops has closed the connections it had; one opened since would keep it from stopping for a while.
		if (RequesterOf(connection) is null || lifetime.ApplicationStopping.IsCancellationRequested)
		{
			Close(connection.Id);
			return;
		}
		_ = Task.Run(() => Run(connection));
	}

	/// <summary>Called when a connection is gone, whatever the reason.</summary>
	public void Close(string connectionId)
	{
		if (!open.TryRemove(connectionId, out var connection))
			return;
		connection.Drop();
		// The device was there all the time the connection was open, without showing its token again.
		devices.Seen(connection.DeviceId);
	}

	public void Publish(BotEvent change)
	{
		Func<IEventClient, Task> send = change switch
		{
			BotEvent.StateChanged(var state) => Message(state.ToEvent(), (client, message) => client.BotStateChanged(message)),
			BotEvent.QueueChanged(var bot, var version, var queue) => Message(
				new QueueChanged(bot, version, queue.ToContract()), (client, message) => client.QueueChanged(message)),
			BotEvent.NowPlayingChanged(var bot, var version, var player) => Message(
				new NowPlayingChanged(bot, version, player.ToContract()), (client, message) => client.NowPlayingChanged(message)),
			BotEvent.PositionChanged(var bot, var version, var item, var position) => Message(
				new PlayerPositionChanged(bot, version, item, position), (client, message) => client.PlayerPositionChanged(message)),
			BotEvent.TrackSkipped(var bot, _, var item, var failure) => Message(
				failure.ToNotification(NotificationKind.TrackSkipped, bot, item.Track?.Title ?? item.Link,
					NotificationTexts.TrackSkipped(item.Track?.Title ?? item.Link, failure.Detail)),
				(client, message) => client.Notification(message)),
			BotEvent.NotResolved(var bot, _, var item, var failure) => Message(
				failure.ToNotification(NotificationKind.NotFound, bot, item.Link, NotificationTexts.NotFound(item.Link, failure.Detail)),
				(client, message) => client.Notification(message)),
			BotEvent.SettingsChanged(var bot, var version, var configuration) => Message(
				new BotSettingsChanged(bot, version, configuration.ToContract(), configuration.Roles.ToContract()),
				(client, message) => client.SettingsChanged(message)),
			BotEvent.Deleted(var bot, _) => Message(new BotDeleted(bot), (client, message) => client.BotDeleted(message)),
			_ => throw new ArgumentOutOfRangeException(nameof(change), change, null),
		};
		// A deleted bot cannot be joined again, so it is not kept either.
		var leave = change is BotEvent.Deleted;
		foreach (var connection in open.Values)
			if (connection.HasJoined(change.BotId))
			{
				connection.Send(change.Audience, send);
				if (leave)
					connection.Leave(change.BotId);
			}

		// Created once for all connections.
		static Func<IEventClient, Task> Message<T>(T message, Func<IEventClient, T, Task> send) =>
			client => send(client, message);
	}

	public void Publish(Core.Devices.DeviceList devices)
	{
		var change = new DevicesChanged(devices.Version, devices.Devices.Select(device => device.ToContract()).ToList());
		Func<IEventClient, Task> send = client => client.DevicesChanged(change);
		// Devices belong to no bot, so every connection is told; the role decides when it is sent.
		foreach (var connection in open.Values)
			connection.Send(RequesterRole.Owner, send);
	}

	/// <summary>A notification of the whole server reaches every connection.</summary>
	public void Notify(Notification notification)
	{
		Func<IEventClient, Task> send = client => client.Notification(notification);
		foreach (var connection in open.Values)
			connection.Send(RequesterRole.Operator, send);
	}

	public void Revoked(Guid deviceId)
	{
		foreach (var connection in open.Values)
			if (connection.DeviceId == deviceId)
				connection.Drop();
	}

	private async Task Run(EventConnection connection)
	{
		try
		{
			await connection.RunAsync(hub.Clients.Client(connection.Id), () => RequesterOf(connection));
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
