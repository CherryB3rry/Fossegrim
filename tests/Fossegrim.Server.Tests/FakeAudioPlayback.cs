using System.Threading.Channels;
using Fossegrim.Core.Media;

namespace Fossegrim.Server.Tests;

/// <summary>Remembers what the bot plays; the test says when its audio starts and ends.</summary>
internal sealed class FakeAudioPlayback : IAudioPlayback
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

	private readonly Channel<IAudioSource> played = Channel.CreateUnbounded<IAudioSource>();
	private readonly Channel<bool> stops = Channel.CreateUnbounded<bool>();

	public event Action<PlaybackEvent>? Changed;

	/// <summary>The source that plays; <c>null</c> when nothing does.</summary>
	public IAudioSource? Current { get; private set; }

	public bool Paused { get; set; }

	public int Volume { get; set; } = -1;

	/// <summary>The next source the bot played.</summary>
	public async Task<IAudioSource> NextPlayed() =>
		await played.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(Patience);

	/// <summary>Completes once the bot stopped the playback after this call or before.</summary>
	public async Task Stopped() =>
		await stops.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(Patience);

	/// <summary>The first audio of the current source was sent.</summary>
	public void Start() => Changed?.Invoke(new PlaybackEvent.Started(Current!));

	/// <summary>So much of the current source was sent.</summary>
	public void Progress(TimeSpan played) => Changed?.Invoke(new PlaybackEvent.Progressed(Current!, played));

	/// <summary>The current source has nothing more.</summary>
	public void End(TrackEndReason reason = TrackEndReason.Finished)
	{
		var ended = Current!;
		Current = null;
		ended.Dispose();
		Changed?.Invoke(new PlaybackEvent.Ended(ended, reason));
	}

	public void Play(IAudioSource source)
	{
		Current?.Dispose();
		Current = source;
		Paused = false;
		played.Writer.TryWrite(source);
	}

	public void Stop()
	{
		Current?.Dispose();
		Current = null;
		stops.Writer.TryWrite(true);
	}
}
