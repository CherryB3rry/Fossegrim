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

/// <summary>What the player of a bot is doing.</summary>
/// <param name="Current">The item that plays or is about to; <c>null</c> when idle.</param>
public sealed record NowPlaying(PlayerState State, QueueItem? Current);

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
}
