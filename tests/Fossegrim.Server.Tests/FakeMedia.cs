using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Threading.Channels;
using Fossegrim.Core.Media;

namespace Fossegrim.Server.Tests;

/// <summary>Stands for YouTube and ffmpeg: knows the tracks the test adds, and opens audio that is never read.</summary>
internal sealed class FakeMedia : IMediaSource, IAudioSourceFactory
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
	private static readonly string[] Hosts = ["www.youtube.com", "youtube.com", "youtu.be"];

	private readonly ConcurrentDictionary<string, Func<Task<TrackInfo>>> tracks = new();
	private readonly ConcurrentDictionary<string, string> brokenStreams = new();
	private readonly Channel<FakeAudioSource> opened = Channel.CreateUnbounded<FakeAudioSource>();
	private ImmutableList<string> resolved = [];
	private ImmutableList<TrackInfo> streamed = [];

	public string Id => "youtube";

	/// <summary>Every query that was resolved, in order.</summary>
	public IReadOnlyList<string> Resolved => resolved;

	/// <summary>Every track a stream was asked for, in order.</summary>
	public IReadOnlyList<TrackInfo> Streamed => streamed;

	/// <summary>Makes a link resolve to a track.</summary>
	public TrackInfo Add(string link, string title, TimeSpan? duration = null)
	{
		var track = new TrackInfo(Id, link, title, duration);
		tracks[link] = () => Task.FromResult(track);
		return track;
	}

	/// <summary>Makes a link resolve to a track once the returned source is completed.</summary>
	public TaskCompletionSource Hold(string link, string title, TimeSpan? duration = null)
	{
		var track = new TrackInfo(Id, link, title, duration);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		tracks[link] = async () =>
		{
			await release.Task;
			return track;
		};
		return release;
	}

	/// <summary>Makes the stream of a link fail to open.</summary>
	public void BreakStream(string link, string reason) => brokenStreams[link] = reason;

	/// <summary>The next audio source that was opened.</summary>
	public async Task<FakeAudioSource> NextOpened() =>
		await opened.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(Patience);

	public bool Accepts(Uri link) => Hosts.Contains(link.Host);

	public async Task<IReadOnlyList<TrackInfo>> ResolveAsync(string query, int maxItems, CancellationToken cancellationToken)
	{
		ImmutableInterlocked.Update(ref resolved, all => all.Add(query));
		if (!tracks.TryGetValue(query, out var track))
			throw new MediaException("This video is unavailable.");
		return [await track().WaitAsync(cancellationToken)];
	}

	public Task<StreamInfo> GetStreamAsync(TrackInfo track, CancellationToken cancellationToken)
	{
		ImmutableInterlocked.Update(ref streamed, all => all.Add(track));
		if (brokenStreams.TryGetValue(track.Link, out var reason))
			throw new MediaException(reason);
		return Task.FromResult(new StreamInfo(new Uri($"https://stream.example/{Uri.EscapeDataString(track.Link)}")));
	}

	public Task<IAudioSource> OpenAsync(StreamInfo stream, TimeSpan start, CancellationToken cancellationToken)
	{
		var source = new FakeAudioSource(stream, start);
		opened.Writer.TryWrite(source);
		return Task.FromResult<IAudioSource>(source);
	}
}

/// <summary>Audio that only the audio pipeline may read.</summary>
internal sealed class FakeAudioSource(StreamInfo stream, TimeSpan start) : IAudioSource
{
	private int reads;

	public StreamInfo Stream => stream;

	public TimeSpan Start => start;

	public int Reads => reads;

	public bool IsDisposed { get; private set; }

	public int Read(Span<byte> pcm)
	{
		Interlocked.Increment(ref reads);
		pcm.Clear();
		return pcm.Length;
	}

	public void Dispose() => IsDisposed = true;
}
