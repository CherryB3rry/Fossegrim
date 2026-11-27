using System.Text.Json.Serialization;

namespace Fossegrim.Contracts;

/// <summary>
/// What a client may call on the hub at <c>/hubs/events</c>. The connection needs a device token like every request.
/// A client joins the bots it shows, loads their state once with <c>GET /api/v1/bots/{id}/state</c> and from then on
/// follows the events. After a reconnect it joins again and loads the state again.
/// </summary>
public interface IEventHub
{
	/// <summary>From now on the events of this bot reach the connection.</summary>
	Task JoinBot(Guid botId);

	Task LeaveBot(Guid botId);
}

/// <summary>
/// The events that the hub sends. Each carries the full state of its part and the state version of its bot.
/// The version grows with every change while the server runs; a client ignores what is older than what it has.
/// Versions may leave gaps, for example for events the role of the device does not receive.
/// </summary>
public interface IEventClient
{
	Task BotStateChanged(BotStateChanged change);

	Task QueueChanged(QueueChanged change);

	Task NowPlayingChanged(NowPlayingChanged change);

	/// <summary>At most about once per second while an item plays. The app moves its progress bar on in between.</summary>
	Task PlayerPositionChanged(PlayerPositionChanged change);

	/// <summary>A short message to show, such as that a track was skipped because it could not be played.</summary>
	Task Notification(Notification notification);

	/// <summary>Only for Owners.</summary>
	Task SettingsChanged(BotSettingsChanged change);

	/// <summary>Only for Owners, whether they have joined a bot or not.</summary>
	Task DevicesChanged(DevicesChanged change);
}

/// <summary>The connection state of a bot.</summary>
public sealed record BotStateChanged(Guid BotId, long Version, string Nickname, BotConnection Connection);

/// <summary>The whole queue of a bot, after items were added, resolved or removed.</summary>
public sealed record QueueChanged(Guid BotId, long Version, IReadOnlyList<QueueItem> Queue);

/// <summary>The player of a bot changed its state or its current item.</summary>
public sealed record NowPlayingChanged(Guid BotId, long Version, NowPlaying Player);

/// <summary>The current item of a bot played on; nothing else of its player changed.</summary>
/// <param name="ItemId">The current item.</param>
public sealed record PlayerPositionChanged(Guid BotId, long Version, Guid ItemId, TimeSpan Position);

/// <summary>Something happened to a bot that the app shows for a moment. Carries no state; the version is that of the bot.</summary>
/// <param name="Item">The item it is about, if any.</param>
/// <param name="Reason">Why, in English as the server or the media source said it.</param>
public sealed record Notification(Guid BotId, long Version, NotificationKind Kind, QueueItem? Item, string Reason);

[JsonConverter(typeof(JsonStringEnumConverter<NotificationKind>))]
public enum NotificationKind
{
	/// <summary>The item could not be played and was skipped.</summary>
	[JsonStringEnumMemberName("trackSkipped")]
	TrackSkipped,
}

/// <summary>The settings of a bot as <c>GET /api/v1/bots/{id}/settings</c> shows them, without secrets.</summary>
public sealed record BotSettingsChanged(Guid BotId, long Version, BotSettings Settings);

/// <summary>
/// The paired devices as <c>GET /api/v1/devices</c> shows them. Sent when a device is paired, renamed, promoted or revoked;
/// a device that is only seen again sends nothing. The version is that of the device list, not of a bot.
/// </summary>
public sealed record DevicesChanged(long Version, IReadOnlyList<PairedDevice> Devices);
