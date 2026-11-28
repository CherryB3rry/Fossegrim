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

	/// <summary>Only for Owners.</summary>
	Task SettingsChanged(BotSettingsChanged change);

	/// <summary>Only for Owners, whether they have joined a bot or not.</summary>
	Task DevicesChanged(DevicesChanged change);

	/// <summary>A short message to show. Those of no bot reach every connection.</summary>
	Task Notification(Notification notification);

	/// <summary>
	/// The bot was deleted, after its last other events. Its events end here, and the connection has left the bot.
	/// </summary>
	Task BotDeleted(BotDeleted deletion);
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

/// <summary>A bot that is gone for good. It is no state, so it has no version.</summary>
public sealed record BotDeleted(Guid BotId);

/// <summary>
/// The settings of a bot as <c>GET /api/v1/bots/{id}/settings</c> shows them, without secrets, and its chat roles as
/// <c>GET /api/v1/bots/{id}/roles</c> shows them. Sent when either changes.
/// </summary>
public sealed record BotSettingsChanged(Guid BotId, long Version, BotSettings Settings, ChatRoles Roles);

/// <summary>
/// The paired devices as <c>GET /api/v1/devices</c> shows them. Sent when a device is paired, renamed, promoted or revoked;
/// a device that is only seen again sends nothing. The version is that of the device list, not of a bot.
/// </summary>
public sealed record DevicesChanged(long Version, IReadOnlyList<PairedDevice> Devices);

/// <summary>Something the app shows for a moment. It is no state, so it has no version.</summary>
/// <param name="Text">The message in English; an app in another language shows its own text for the kind.</param>
/// <param name="BotId">The bot it is about; <c>null</c> for the whole server.</param>
public sealed record Notification(NotificationKind Kind, string Text, Guid? BotId)
{
	/// <summary>
	/// Of <see cref="NotificationKind.TrackSkipped"/>: the title of the track. Of <see cref="NotificationKind.NotFound"/>:
	/// the link or search term. <c>null</c> for other kinds.
	/// </summary>
	public string? Track { get; init; }

	/// <summary>Why the track was skipped or removed; <c>null</c> for other kinds.</summary>
	public PlaybackProblem? Reason { get; init; }

	/// <summary>What the source said, in its own words, usually English; only of <see cref="PlaybackProblem.Unavailable"/>.</summary>
	public string? SourceSays { get; init; }
}

/// <summary>Why a track could not be found or played.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PlaybackProblem>))]
public enum PlaybackProblem
{
	/// <summary>A search or a link found nothing.</summary>
	[JsonStringEnumMemberName("nothingFound")]
	NothingFound,

	/// <summary>The source refused the track and said why, in <see cref="Notification.SourceSays"/>.</summary>
	[JsonStringEnumMemberName("unavailable")]
	Unavailable,

	/// <summary>The link or the source of a track can no longer be played.</summary>
	[JsonStringEnumMemberName("notPlayable")]
	NotPlayable,

	/// <summary>yt-dlp on the server is too old for YouTube.</summary>
	[JsonStringEnumMemberName("toolTooOld")]
	ToolTooOld,

	/// <summary>yt-dlp or ffmpeg did not start, did not answer in time, or gave no usable answer.</summary>
	[JsonStringEnumMemberName("toolFailed")]
	ToolFailed,

	/// <summary>No audio could be read from the stream.</summary>
	[JsonStringEnumMemberName("noAudio")]
	NoAudio,

	/// <summary>The stream broke off while it played.</summary>
	[JsonStringEnumMemberName("streamBroke")]
	StreamBroke,

	/// <summary>Anything else.</summary>
	[JsonStringEnumMemberName("unexpected")]
	Unexpected,
}

[JsonConverter(typeof(JsonStringEnumConverter<NotificationKind>))]
public enum NotificationKind
{
	/// <summary>yt-dlp failed in a way that means it is too old for YouTube. <c>GET /api/v1/status</c> shows it as well.</summary>
	[JsonStringEnumMemberName("ytDlpTooOld")]
	YtDlpTooOld,

	/// <summary>A track of the bot could not be played and was skipped. Only connections that joined the bot get it.</summary>
	[JsonStringEnumMemberName("trackSkipped")]
	TrackSkipped,

	/// <summary>
	/// Nothing could be played for a link or search term, so it was removed from the queue. Only connections that joined
	/// the bot get it.
	/// </summary>
	[JsonStringEnumMemberName("notFound")]
	NotFound,
}
