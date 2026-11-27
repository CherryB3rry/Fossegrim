namespace Fossegrim.Core.Settings;

/// <summary>Settings of the whole server that Owners change at runtime.</summary>
/// <param name="NetworkAccess">Whether other machines shall reach the server. Takes effect on its next start.</param>
/// <param name="LogLevel">Takes effect at once.</param>
/// <param name="PlaylistLimit">How many tracks a playlist adds at most. Takes effect with the next playlist.</param>
/// <param name="Tools">Takes effect at once.</param>
/// <param name="NowPlayingMessage">Whether the bots say in their channel what plays. Takes effect with the next track.</param>
/// <param name="Language">What the bots write in chat. Takes effect with the next message.</param>
public sealed record ServerSettings(
	bool NetworkAccess, ServerLogLevel LogLevel, int PlaylistLimit, ToolSettings Tools, bool NowPlayingMessage,
	Language Language)
{
	public const int DefaultPlaylistLimit = 100;
	public const int MaxPlaylistLimit = 1000;
}
