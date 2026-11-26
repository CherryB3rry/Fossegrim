using Fossegrim.Core.Media;
using Fossegrim.Media.Processes;

namespace Fossegrim.Media;

/// <summary>Plays links to YouTube through yt-dlp. Accepts no other hosts, so that it never fetches other addresses.</summary>
public sealed class YoutubeSource(IProcessRunner runner, MediaTools tools) : IMediaSource
{
	private static readonly HashSet<string> Hosts =
		new(["youtube.com", "www.youtube.com", "m.youtube.com", "music.youtube.com", "youtu.be"], StringComparer.OrdinalIgnoreCase);

	private readonly YoutubeDl youtubeDl = new(runner, tools);

	public string Id => "youtube";

	public bool Accepts(Uri link) =>
		link.IsAbsoluteUri
		&& (link.Scheme == Uri.UriSchemeHttps || link.Scheme == Uri.UriSchemeHttp)
		&& link.IsDefaultPort
		&& link.UserInfo.Length == 0
		&& Hosts.Contains(link.Host);

	public async Task<IReadOnlyList<TrackInfo>> ResolveAsync(string query, int maxItems, CancellationToken cancellationToken)
	{
		var link = Checked(query);
		var video = await youtubeDl.GetSingleVideo(link, cancellationToken);
		if (string.IsNullOrWhiteSpace(video.title))
			throw new MediaException("yt-dlp found no title.");
		var page = video.webpage_url is { } found && Uri.TryCreate(found, UriKind.Absolute, out var foundLink) && Accepts(foundLink)
			? found
			: link;
		var duration = video.duration is > 0 and var seconds ? TimeSpan.FromSeconds(Math.Round(seconds)) : (TimeSpan?)null;
		return [new TrackInfo(Id, page, video.title, duration)];
	}

	public async Task<StreamInfo> GetStreamAsync(TrackInfo track, CancellationToken cancellationToken)
	{
		var video = await youtubeDl.GetAudioStream(Checked(track.Link), cancellationToken);
		if (video.url is not { } found || !Uri.TryCreate(found, UriKind.Absolute, out var url)
			|| (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
			throw new MediaException("yt-dlp found no audio stream.");
		return new StreamInfo(url);
	}

	private string Checked(string query) =>
		Uri.TryCreate(query, UriKind.Absolute, out var link) && Accepts(link)
			? query
			: throw new MediaException("Only YouTube links can be played.");
}
