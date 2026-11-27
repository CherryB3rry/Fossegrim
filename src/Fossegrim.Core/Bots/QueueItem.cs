using System.Collections.Immutable;
using Fossegrim.Core.Media;

namespace Fossegrim.Core.Bots;

/// <summary>Something someone asked to play.</summary>
/// <param name="Link">The link as it was given, never a stream address.</param>
/// <param name="Track"><c>null</c> while the link is being resolved.</param>
public sealed record QueueItem(Guid Id, string Link, RequestedBy RequestedBy, TrackInfo? Track)
{
	public bool IsResolved => Track is not null;
}

/// <summary>Who asked for an item, as it is kept with the item.</summary>
/// <param name="Id">The <see cref="Requester.Id"/>.</param>
public sealed record RequestedBy(string Id, string Name);

/// <summary>What the player is doing.</summary>
/// <param name="Current">The item that plays or is about to; <c>null</c> when idle.</param>
public sealed record PlayerView(PlayerState State, QueueItem? Current)
{
	public static PlayerView Idle { get; } = new(PlayerState.Idle, null);
}

/// <summary>What plays and what follows, as anyone who listens may know it.</summary>
/// <param name="Queue">What plays after the current item, in this order.</param>
public sealed record PlaybackView(PlayerView Player, ImmutableList<QueueItem> Queue);

public enum PlayerState
{
	/// <summary>Nothing plays.</summary>
	Idle,

	/// <summary>The current item is being prepared: a fresh stream, the audio opened.</summary>
	Starting,

	/// <summary>The audio of the current item is being sent.</summary>
	Playing,

	/// <summary>The current item waits where it was paused.</summary>
	Paused,
}
