namespace Fossegrim.Media;

/// <summary>
/// Where the external programs are: a path, or a name that is looked up on the search path. The tool checks change
/// them while the server runs; every call of a program uses what is set at its start.
/// </summary>
public sealed class MediaTools
{
	private volatile Paths current;

	/// <param name="Deno">The JavaScript runtime for yt-dlp; <c>null</c> when there is none that works.</param>
	public MediaTools(string YtDlp = "yt-dlp", string Ffmpeg = "ffmpeg", string? Deno = null) =>
		current = new Paths(YtDlp, Ffmpeg, Deno);

	public string YtDlp => current.YtDlp;

	public string Ffmpeg => current.Ffmpeg;

	public string? Deno => current.Deno;

	/// <summary>yt-dlp failed with an error that means it is too old for YouTube.</summary>
	public event Action? YtDlpTooOld;

	/// <summary>A call of yt-dlp succeeded.</summary>
	public event Action? YtDlpWorked;

	/// <summary>What every call of yt-dlp starts with: the JavaScript runtime it shall use, if there is one.</summary>
	internal IReadOnlyList<string> YtDlpOptions => current.Deno is { } deno ? ["--js-runtimes", $"deno:{deno}"] : [];

	internal void Use(string ytDlp, string ffmpeg, string? deno) => current = new Paths(ytDlp, ffmpeg, deno);

	internal void ReportYtDlpTooOld() => YtDlpTooOld?.Invoke();

	internal void ReportYtDlpWorked() => YtDlpWorked?.Invoke();

	private sealed record Paths(string YtDlp, string Ffmpeg, string? Deno);
}
