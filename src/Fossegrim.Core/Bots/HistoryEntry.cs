namespace Fossegrim.Core.Bots;

/// <summary>A track that a bot played.</summary>
/// <param name="Link">The page of the track, to find it again.</param>
/// <param name="RequestedBy">The name of whoever asked for it, as it was then.</param>
/// <param name="PlayedAt">When it started to play.</param>
public sealed record HistoryEntry(string Title, string Link, string RequestedBy, DateTimeOffset PlayedAt)
{
	/// <summary>How many tracks a bot keeps; older ones are dropped.</summary>
	public const int MaxEntries = 100;
}
