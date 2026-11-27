namespace Fossegrim.Core.Settings;

/// <summary>Which yt-dlp and which JavaScript runtime the server uses.</summary>
/// <param name="YtDlp">The server's own copy, or one the Owner installed.</param>
/// <param name="YtDlpPath">The yt-dlp of the system; <c>null</c> to look for <c>yt-dlp</c> on the search path.</param>
/// <param name="YtDlpUpdates">Whether the server keeps its own copy up to date. It then asks GitHub once a day.</param>
/// <param name="DenoPath">Deno, which yt-dlp needs for YouTube; <c>null</c> to look for <c>deno</c> on the search path.</param>
public sealed record ToolSettings(YtDlpSource YtDlp, string? YtDlpPath, bool YtDlpUpdates, string? DenoPath)
{
	public const int MaxPathLength = 1024;

	public static readonly ToolSettings Default = new(YtDlpSource.Managed, null, YtDlpUpdates: true, null);

	/// <summary>A path must be complete, because the search path and the working directory of a service are not the Owner's.</summary>
	internal bool IsValid => IsValidPath(YtDlpPath) && IsValidPath(DenoPath);

	private static bool IsValidPath(string? path) =>
		path is null || (path.Length <= MaxPathLength && !path.Any(char.IsControl) && Path.IsPathFullyQualified(path));
}

public enum YtDlpSource
{
	/// <summary>The official release, which the server downloads into its data directory.</summary>
	Managed,

	System,
}
