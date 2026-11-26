namespace Fossegrim.Media;

/// <summary>Where the external programs are: a path, or a name that is looked up on the search path.</summary>
public sealed record MediaTools(string YtDlp = "yt-dlp", string Ffmpeg = "ffmpeg");
