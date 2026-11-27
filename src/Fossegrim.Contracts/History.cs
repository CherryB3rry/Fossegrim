namespace Fossegrim.Contracts;

/// <summary>One entry of <c>GET /api/v1/bots/{id}/history</c>: the last 100 played tracks, newest first.</summary>
/// <param name="Link">The page of the track.</param>
/// <param name="RequestedBy">The name of the device or TeamSpeak user who asked for it.</param>
/// <param name="PlayedAt">When it started to play.</param>
public sealed record HistoryEntry(string Title, string Link, string RequestedBy, DateTimeOffset PlayedAt);
