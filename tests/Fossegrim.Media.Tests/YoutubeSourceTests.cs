using Fossegrim.Core.Media;
using Fossegrim.Media.Processes;

namespace Fossegrim.Media.Tests;

/// <summary>The YouTube source on the process seam: what it passes to yt-dlp, and how it reads what yt-dlp answers.</summary>
public sealed class YoutubeSourceTests
{
	private const string Zoo = "https://www.youtube.com/watch?v=jNQXAC9IVRw";

	private readonly FakeProcessRunner runner = new();
	private readonly YoutubeSource source;

	public YoutubeSourceTests() => source = new YoutubeSource(runner, new MediaTools("/opt/yt-dlp", "/opt/ffmpeg"));

	[Theory]
	[InlineData("https://www.youtube.com/watch?v=jNQXAC9IVRw")]
	[InlineData("http://youtube.com/watch?v=jNQXAC9IVRw")]
	[InlineData("https://m.youtube.com/watch?v=jNQXAC9IVRw")]
	[InlineData("https://music.youtube.com/watch?v=jNQXAC9IVRw")]
	[InlineData("https://youtu.be/jNQXAC9IVRw")]
	[InlineData("https://WWW.YouTube.com/watch?v=jNQXAC9IVRw")]
	[InlineData("https://www.youtube.com:443/watch?v=jNQXAC9IVRw")]
	public void AcceptsLinksToYouTube(string link) => Assert.True(source.Accepts(new Uri(link)));

	[Theory]
	[InlineData("https://example.com/watch?v=jNQXAC9IVRw")]
	[InlineData("https://youtube.com.example.net/watch?v=jNQXAC9IVRw")]
	[InlineData("https://notyoutube.com/watch?v=jNQXAC9IVRw")]
	[InlineData("https://gaming.youtube.com/watch?v=jNQXAC9IVRw")]
	[InlineData("ftp://www.youtube.com/watch?v=jNQXAC9IVRw")]
	[InlineData("file:///etc/passwd")]
	[InlineData("https://www.youtube.com:8080/watch?v=jNQXAC9IVRw")]
	[InlineData("https://user:password@www.youtube.com/watch?v=jNQXAC9IVRw")]
	[InlineData("https://127.0.0.1/watch?v=jNQXAC9IVRw")]
	public void RefusesEveryOtherLink(string link) => Assert.False(source.Accepts(new Uri(link)));

	[Fact]
	public async Task ResolvingRunsYtDlpWithoutConfigAndWithTheLinkAfterTheOptions()
	{
		runner.AnswerWith("track.json");

		await source.ResolveAsync(Zoo, 1, TestContext.Current.CancellationToken);

		var (request, limits) = Assert.Single(runner.Runs);
		Assert.Equal("/opt/yt-dlp", request.FileName);
		Assert.Equal(["--ignore-config", "--no-warnings", "--no-playlist", "--dump-single-json", "--", Zoo], request.Arguments);
		Assert.Equal(TimeSpan.FromSeconds(30), limits?.Timeout);
		Assert.True(limits?.MaxOutputBytes > 0);
		Assert.True(limits?.MaxErrorBytes > 0);
	}

	[Fact]
	public async Task ResolvingReadsTitleDurationAndPageOfTheTrack()
	{
		runner.AnswerWith("track.json");

		var tracks = await source.ResolveAsync("https://youtu.be/jNQXAC9IVRw", 1, TestContext.Current.CancellationToken);

		Assert.Equal([new TrackInfo("youtube", Zoo, "Me at the zoo", TimeSpan.FromSeconds(19))], tracks);
	}

	[Theory]
	[InlineData("-exec=rm -rf /")]
	[InlineData("--exec rm")]
	[InlineData("https://example.com/video")]
	[InlineData("some search words")]
	public async Task QueryThatIsNoLinkToYouTubeNeverReachesYtDlp(string query)
	{
		await Assert.ThrowsAsync<MediaException>(() => source.ResolveAsync(query, 1, TestContext.Current.CancellationToken));

		Assert.Empty(runner.Runs);
	}

	[Fact]
	public async Task LinkThatStartsLikeAnOptionStaysAfterTheOptions()
	{
		runner.AnswerWith("track.json");
		const string link = "https://www.youtube.com/watch?v=-exec";

		await source.ResolveAsync(link, 1, TestContext.Current.CancellationToken);

		Assert.Equal(["--", link], runner.Request.Arguments.TakeLast(2));
	}

	[Fact]
	public async Task ErrorOfYtDlpIsReportedWithoutItsPrefix()
	{
		runner.AnswerWith("", exitCode: 1, recordedError: "unavailable.stderr.txt");

		var error = await Assert.ThrowsAsync<MediaException>(() => source.ResolveAsync(Zoo, 1, TestContext.Current.CancellationToken));

		Assert.Equal("This video is unavailable", error.Message);
	}

	[Theory]
	[InlineData("")]
	[InlineData("not json")]
	[InlineData("{}")]
	[InlineData("{\"title\": 5}")]
	public async Task OutputThatIsNoTrackIsAnError(string output)
	{
		runner.AnswerWith(output);

		await Assert.ThrowsAsync<MediaException>(() => source.ResolveAsync(Zoo, 1, TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task StreamIsAskedForAgainWithAnAudioFormat()
	{
		runner.AnswerWith("track.json");
		var track = new TrackInfo("youtube", Zoo, "Me at the zoo", TimeSpan.FromSeconds(19));

		var stream = await source.GetStreamAsync(track, TestContext.Current.CancellationToken);

		var (request, limits) = Assert.Single(runner.Runs);
		Assert.Equal(
			["--ignore-config", "--no-warnings", "--no-playlist", "--format", "bestaudio/best", "--dump-single-json", "--", Zoo],
			request.Arguments);
		Assert.Equal(TimeSpan.FromSeconds(30), limits?.Timeout);
		Assert.Equal("rr1---sn-example.googlevideo.com", stream.Url.Host);
		Assert.Contains("itag=251", stream.Url.Query);
	}

	[Theory]
	[InlineData("{\"title\": \"Zoo\", \"url\": \"file:///etc/passwd\"}")]
	[InlineData("{\"title\": \"Zoo\", \"url\": \"concat:https://a|https://b\"}")]
	[InlineData("{\"title\": \"Zoo\"}")]
	public async Task StreamThatIsNoWebAddressIsRefused(string output)
	{
		runner.AnswerWith(output);
		var track = new TrackInfo("youtube", Zoo, "Zoo", null);

		await Assert.ThrowsAsync<MediaException>(() => source.GetStreamAsync(track, TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task TrackOfAnotherHostIsNeverStreamed()
	{
		var track = new TrackInfo("youtube", "https://example.com/video", "Zoo", null);

		await Assert.ThrowsAsync<MediaException>(() => source.GetStreamAsync(track, TestContext.Current.CancellationToken));

		Assert.Empty(runner.Runs);
	}
}
