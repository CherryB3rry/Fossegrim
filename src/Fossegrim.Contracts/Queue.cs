using System.Text.Json.Serialization;

namespace Fossegrim.Contracts;

/// <summary>Body of <c>POST /api/v1/bots/{id}/queue</c>.</summary>
/// <param name="Query">
/// A YouTube link (http or https) to a video or a playlist, or a search term, of which the first result is used.
/// A playlist adds its tracks up to the playlist limit of the server settings.
/// </param>
public sealed record EnqueueRequest(string? Query);

/// <summary>
/// Answer of <c>POST /api/v1/bots/{id}/queue</c>: the item is in the queue and being resolved. <c>QueueChanged</c> tells
/// when it has its title, or when it was removed because nothing was found.
/// </summary>
public sealed record EnqueueResponse(Guid ItemId);

/// <summary>Something someone asked to play.</summary>
/// <param name="Link">The link or search term as it was given; for a track of a playlist, the link of the track.</param>
/// <param name="Title"><c>null</c> while resolving.</param>
/// <param name="Duration"><c>null</c> while resolving, and for live streams.</param>
/// <param name="RequestedBy">The name of the device or TeamSpeak user who asked for it.</param>
public sealed record QueueItem(Guid Id, string Link, string? Title, TimeSpan? Duration, string RequestedBy, QueueItemState State);

[JsonConverter(typeof(JsonStringEnumConverter<QueueItemState>))]
public enum QueueItemState
{
	/// <summary>The link is being looked up; title and duration follow.</summary>
	[JsonStringEnumMemberName("resolving")]
	Resolving,

	[JsonStringEnumMemberName("ready")]
	Ready,
}

/// <summary>Body of <c>POST /api/v1/bots/{id}/player/skip</c>.</summary>
/// <param name="CurrentItemId">
/// The item the client saw playing. When another one plays by now, nothing is skipped and the answer is <c>409</c>, so that
/// two clients that skip at the same time skip one track.
/// </param>
public sealed record SkipRequest([property: JsonRequired] Guid CurrentItemId);

/// <summary>Body of <c>PUT /api/v1/bots/{id}/queue/{itemId}/position</c>, which puts an item of the queue at another place.</summary>
/// <param name="Position">
/// From 0 for the item that plays next; a number beyond the end puts it last. The current item is not in the queue and
/// cannot be moved.
/// </param>
public sealed record MoveRequest([property: JsonRequired] int Position);

/// <summary>Body of <c>PUT /api/v1/bots/{id}/player/position</c>, which goes on at another position of the current item.</summary>
/// <param name="CurrentItemId">
/// The item the client saw playing. When another one plays by now, nothing changes and the answer is <c>409</c>.
/// </param>
/// <param name="Position">
/// From 0 to the duration of the item. An item whose duration is not known, such as a live stream, cannot be moved in.
/// What is paused stays paused and goes on from there.
/// </param>
public sealed record SeekRequest([property: JsonRequired] Guid CurrentItemId, [property: JsonRequired] TimeSpan Position);

/// <summary>Body of <c>PUT /api/v1/bots/{id}/player/volume</c>.</summary>
/// <param name="Volume">From 0 to 100.</param>
public sealed record VolumeRequest([property: JsonRequired] int Volume);

/// <summary>What the player of a bot is doing.</summary>
/// <param name="Current">The item that plays or is about to; <c>null</c> when idle.</param>
/// <param name="Volume">From 0 to 100; 50 until someone changes it. It stays across restarts of the server.</param>
/// <param name="Position">How far the current item got. <c>PlayerPositionChanged</c> tells while it plays.</param>
public sealed record NowPlaying(PlayerState State, QueueItem? Current, int Volume, TimeSpan Position);

[JsonConverter(typeof(JsonStringEnumConverter<PlayerState>))]
public enum PlayerState
{
	/// <summary>Nothing plays.</summary>
	[JsonStringEnumMemberName("idle")]
	Idle,

	/// <summary>The current item is being prepared.</summary>
	[JsonStringEnumMemberName("starting")]
	Starting,

	[JsonStringEnumMemberName("playing")]
	Playing,

	/// <summary>The current item waits where it was paused.</summary>
	[JsonStringEnumMemberName("paused")]
	Paused,
}
