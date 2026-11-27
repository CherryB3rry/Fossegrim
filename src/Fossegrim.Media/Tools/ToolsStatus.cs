namespace Fossegrim.Media.Tools;

/// <summary>What the last check found of the external programs.</summary>
public sealed record ToolsStatus(ToolStatus YtDlp, ToolStatus Ffmpeg, ToolStatus Deno)
{
	public static readonly ToolsStatus Checking = new(ToolStatus.Checking, ToolStatus.Checking, ToolStatus.Checking);
}

/// <param name="Version">What the program says its version is; <c>null</c> when it is missing or does not say.</param>
public sealed record ToolStatus(ToolState State, string? Version)
{
	public static readonly ToolStatus Checking = new(ToolState.Checking, null);
	public static readonly ToolStatus Missing = new(ToolState.Missing, null);
}

public enum ToolState
{
	/// <summary>The first check since the start of the server has not ended yet.</summary>
	Checking,
	Found,
	Missing,

	/// <summary>
	/// Deno is older than yt-dlp needs, or yt-dlp failed in a way that means it is too old for YouTube. yt-dlp stays so
	/// until another version of it is found or a call of it succeeds.
	/// </summary>
	TooOld,
}
