using Fossegrim.Core.Media;
using Microsoft.Extensions.Time.Testing;

namespace Fossegrim.Media.Tests;

/// <summary>The ffmpeg audio source on the process seam: what it passes to ffmpeg, and how it reads what ffmpeg writes.</summary>
public sealed class FfmpegAudioSourceTests
{
	private static readonly StreamInfo Stream = new(new Uri("https://rr1---sn-example.googlevideo.com/videoplayback?itag=251&ip=192.0.2.1"));

	private readonly FakeProcessRunner runner = new();
	private readonly FakeTimeProvider clock = new();
	private readonly FfmpegAudioSourceFactory factory;

	public FfmpegAudioSourceTests() => factory = new FfmpegAudioSourceFactory(runner, new MediaTools("/opt/yt-dlp", "/opt/ffmpeg"), clock);

	[Fact]
	public async Task FfmpegMayOnlyOpenWebAddressesAndWritesPcm()
	{
		runner.Started = _ => new FakeRunningProcess([1, 2, 3, 4]);

		using var source = await factory.OpenAsync(Stream, TimeSpan.Zero, TestContext.Current.CancellationToken);

		var request = runner.Request;
		Assert.Equal("/opt/ffmpeg", request.FileName);
		Assert.Equal(
		[
			"-hide_banner", "-nostats", "-nostdin", "-loglevel", "error", "-threads", "1",
			"-protocol_whitelist", "https,tls,tcp,http",
			"-reconnect", "1", "-reconnect_on_http_error", "4xx,5xx", "-reconnect_delay_max", "8",
			"-i", Stream.Url.AbsoluteUri,
			"-vn", "-ac", "2", "-ar", "48000", "-f", "s16le", "-acodec", "pcm_s16le", "pipe:1",
		], request.Arguments);
	}

	[Fact]
	public async Task FfmpegConnectsAgainWhenTheStreamIsRefusedAtFirst()
	{
		// YouTube answers 403 for the first seconds after yt-dlp handed out a stream address.
		runner.Started = _ => new FakeRunningProcess([1, 2, 3, 4]);

		using var source = await factory.OpenAsync(Stream, TimeSpan.Zero, TestContext.Current.CancellationToken);

		var arguments = runner.Request.Arguments.ToList();
		var input = arguments.IndexOf("-i");
		Assert.Equal("1", arguments[arguments.IndexOf("-reconnect") + 1]);
		Assert.Equal("4xx,5xx", arguments[arguments.IndexOf("-reconnect_on_http_error") + 1]);
		Assert.True(arguments.IndexOf("-reconnect") < input);
		Assert.True(arguments.IndexOf("-reconnect_on_http_error") < input);
	}

	[Fact]
	public async Task StartPositionIsGivenBeforeTheInput()
	{
		runner.Started = _ => new FakeRunningProcess([1, 2, 3, 4]);

		using var source = await factory.OpenAsync(Stream, new TimeSpan(0, 1, 2, 3, 450), TestContext.Current.CancellationToken);

		var arguments = runner.Request.Arguments;
		var seek = arguments.ToList().IndexOf("-ss");
		Assert.Equal("01:02:03.450", arguments[seek + 1]);
		Assert.True(seek < arguments.ToList().IndexOf("-i"));
	}

	[Theory]
	[InlineData("file:///etc/passwd")]
	[InlineData("ftp://example.com/audio")]
	public async Task StreamThatIsNoWebAddressIsNeverOpened(string url)
	{
		await Assert.ThrowsAsync<MediaException>(() =>
			factory.OpenAsync(new StreamInfo(new Uri(url)), TimeSpan.Zero, TestContext.Current.CancellationToken));

		Assert.Empty(runner.Runs);
	}

	[Fact]
	public async Task SourceReadsWhatFfmpegWritesAndThenEnds()
	{
		runner.Started = _ => new FakeRunningProcess([1, 2, 3, 4, 5, 6]);
		using var source = await factory.OpenAsync(Stream, TimeSpan.Zero, TestContext.Current.CancellationToken);

		var read = new List<byte>();
		var buffer = new byte[4];
		int count;
		while ((count = source.Read(buffer)) > 0)
			read.AddRange(buffer[..count]);

		Assert.Equal([1, 2, 3, 4, 5, 6], read);
		Assert.Equal(0, source.Read(buffer));
	}

	[Fact]
	public async Task FfmpegThatEndsWithAnErrorBreaksOffTheStream()
	{
		runner.Started = _ => new FakeRunningProcess([1, 2], exitCode: 1, error: "Connection reset by peer");
		using var source = await factory.OpenAsync(Stream, TimeSpan.Zero, TestContext.Current.CancellationToken);
		var buffer = new byte[4];
		source.Read(buffer);

		var error = Assert.Throws<MediaException>(() => source.Read(buffer));

		Assert.Contains("Connection reset by peer", error.Message);
	}

	[Fact]
	public async Task FfmpegThatWritesNothingCannotBeOpened()
	{
		var process = new FakeRunningProcess([], exitCode: 1, error: "403 Forbidden");
		runner.Started = _ => process;

		var error = await Assert.ThrowsAsync<MediaException>(() =>
			factory.OpenAsync(Stream, TimeSpan.Zero, TestContext.Current.CancellationToken));

		Assert.Contains("403 Forbidden", error.Message);
		Assert.True(process.IsKilled);
	}

	[Fact]
	public async Task FfmpegThatWritesNothingFor30SecondsIsKilled()
	{
		var process = new FakeRunningProcess([], hangs: true);
		runner.Started = _ => process;

		var opening = factory.OpenAsync(Stream, TimeSpan.Zero, TestContext.Current.CancellationToken);
		clock.Advance(TimeSpan.FromSeconds(29));
		Assert.False(opening.IsCompleted);
		clock.Advance(TimeSpan.FromSeconds(1));

		await Assert.ThrowsAsync<MediaException>(() => opening);
		Assert.True(process.IsKilled);
	}

	[Fact]
	public async Task StreamThatStallsFor30SecondsBreaksOff()
	{
		var process = new FakeRunningProcess([1, 2, 3, 4], hangs: true);
		runner.Started = _ => process;
		using var source = await factory.OpenAsync(Stream, TimeSpan.Zero, TestContext.Current.CancellationToken);
		var buffer = new byte[4];
		source.Read(buffer);

		var reading = Task.Run(() => source.Read(buffer), TestContext.Current.CancellationToken);
		await process.Waits;
		clock.Advance(TimeSpan.FromSeconds(29));
		Assert.False(reading.IsCompleted);
		clock.Advance(TimeSpan.FromSeconds(1));

		var error = await Assert.ThrowsAsync<MediaException>(() => reading.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
		Assert.Equal(MediaProblem.StreamBroke, error.Problem);
		Assert.True(process.IsKilled);
	}

	[Fact]
	public async Task TimeBetweenReadsIsNoStall()
	{
		runner.Started = _ => new FakeRunningProcess([1, 2, 3, 4, 5, 6]);
		using var source = await factory.OpenAsync(Stream, TimeSpan.Zero, TestContext.Current.CancellationToken);
		var buffer = new byte[4];
		source.Read(buffer);

		clock.Advance(TimeSpan.FromMinutes(5));

		Assert.Equal(2, source.Read(buffer));
	}

	[Fact]
	public async Task DisposingTheSourceKillsFfmpeg()
	{
		var process = new FakeRunningProcess([1, 2, 3, 4]);
		runner.Started = _ => process;
		var source = await factory.OpenAsync(Stream, TimeSpan.Zero, TestContext.Current.CancellationToken);

		source.Dispose();

		Assert.True(process.IsKilled);
	}
}
