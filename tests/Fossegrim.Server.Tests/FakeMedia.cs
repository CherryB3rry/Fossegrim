using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Threading.Channels;
using Fossegrim.Core.Media;

namespace Fossegrim.Server.Tests;

/// <summary>Stands for YouTube and ffmpeg: knows the tracks, searches and playlists the test adds, and opens audio that is never read.</summary>
internal sealed class FakeMedia : IMediaSource, IAudioSourceFactory
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
	private static readonly string[] Hosts = ["www.youtube.com", "youtube.com", "youtu.be"];

	private readonly ConcurrentDictionary<string, Func<int, Task<IReadOnlyList<TrackInfo>>>> tracks = new();
	private readonly ConcurrentDictionary<string, string> brokenStreams = new();
	private readonly Channel<FakeAudioSource> opened = Channel.CreateUnbounded<FakeAudioSource>();
	private ImmutableList<(string Query, int MaxItems)> resolutions = [];
	private ImmutableList<TrackInfo> streamed = [];

	public string Id => "youtube";

	/// <summary>Every query that was resolved, in order.</summary>
	public IReadOnlyList<string> Resolved => [.. resolutions.Select(resolution => resolution.Query)];

	/// <summary>Every query that was resolved with the number of tracks it was allowed to give, in order.</summary>
	public IReadOnlyList<(string Query, int MaxItems)> Resolutions => resolutions;

	/// <summary>Every track a stream was asked for, in order.</summary>
	public IReadOnlyList<TrackInfo> Streamed => streamed;

	/// <summary>Makes a link resolve to a track.</summary>
	public TrackInfo Add(string link, string title, TimeSpan? duration = null)
	{
		var track = new TrackInfo(Id, link, title, duration);
		tracks[link] = _ => Task.FromResult<IReadOnlyList<TrackInfo>>([track]);
		return track;
	}

	/// <summary>Makes a search term find the track of a link.</summary>
	public TrackInfo AddSearch(string term, string link, string title, TimeSpan? duration = null)
	{
		var track = new TrackInfo(Id, link, title, duration);
		tracks[term] = _ => Task.FromResult<IReadOnlyList<TrackInfo>>([track]);
		return track;
	}

	/// <summary>Makes a link resolve to as many of these tracks as it is allowed to give.</summary>
	public void AddPlaylist(string link, params TrackInfo[] entries) =>
		tracks[link] = maxItems => Task.FromResult<IReadOnlyList<TrackInfo>>([.. entries.Take(maxItems)]);

	/// <summary>A track of this source, to be part of a playlist.</summary>
	public TrackInfo Track(string link, string title, TimeSpan? duration = null) => new(Id, link, title, duration);

	/// <summary>Makes a link resolve to a track once the returned source is completed.</summary>
	public TaskCompletionSource Hold(string link, string title, TimeSpan? duration = null)
	{
		var track = new TrackInfo(Id, link, title, duration);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		tracks[link] = async _ =>
		{
			await release.Task;
			return [track];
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
		ImmutableInterlocked.Update(ref resolutions, all => all.Add((query, maxItems)));
		if (!tracks.TryGetValue(query, out var found))
			throw new MediaException("This video is unavailable.");
		return await found(maxItems).WaitAsync(cancellationToken);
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
