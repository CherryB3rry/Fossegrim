using System.Threading.Channels;
using Fossegrim.Core.Bots;
using Fossegrim.Core.Media;
using Microsoft.Extensions.Logging.Abstractions;
using TSLib.Testing;

namespace Fossegrim.TeamSpeak.Tests;

/// <summary>The audio pipeline against a fake server, with sources of a few frames of PCM.</summary>
public sealed class TeamSpeakAudioTests : IAsyncDisposable
{
	/// <summary>20 ms of 48 kHz 16-bit stereo.</summary>
	private const int FrameBytes = 3840;

	private static readonly Secret Identity = new TeamSpeakIdentities().Create();

	private readonly FakeTeamSpeakServer server = FakeTeamSpeakServer.Start();
	private readonly IVoiceConnection connection =
		new TeamSpeakConnectionFactory(NullLoggerFactory.Instance, TimeProvider.System).Create();
	private readonly Channel<PlaybackEvent> changes = Channel.CreateUnbounded<PlaybackEvent>();

	public TeamSpeakAudioTests() => connection.Audio.Changed += change => changes.Writer.TryWrite(change);

	[Fact]
	public async Task SourceIsSentAsVoiceUntilItEnds()
	{
		await Connect();
		var source = new PcmSource(frames: 5);

		connection.Audio.Play(source);

		Assert.Equal(new PlaybackEvent.Started(source), await NextChange());
		Assert.Equal(new PlaybackEvent.Ended(source, TrackEndReason.Finished), await NextChange());
		Assert.True(source.IsDisposed);
		await Until(() => server.VoicePackets >= 5);
	}

	[Fact]
	public async Task EverySecondThatWasSentIsReported()
	{
		await Connect();
		var source = new PcmSource(frames: 60);

		connection.Audio.Play(source);

		Assert.Equal(new PlaybackEvent.Started(source), await NextChange());
		Assert.Equal(new PlaybackEvent.Progressed(source, TimeSpan.FromSeconds(1)), await NextChange());
		Assert.Equal(new PlaybackEvent.Ended(source, TrackEndReason.Finished), await NextChange());
	}

	[Fact]
	public async Task SourceThatBreaksOffEndsWithAnError()
	{
		await Connect();
		var source = new PcmSource(frames: 2, breaks: true);

		connection.Audio.Play(source);

		Assert.Equal(new PlaybackEvent.Started(source), await NextChange());
		Assert.Equal(new PlaybackEvent.Ended(source, TrackEndReason.Error), await NextChange());
		Assert.True(source.IsDisposed);
	}

	[Fact]
	public async Task NextSourceReplacesTheOneBefore()
	{
		await Connect();
		var first = new PcmSource(frames: 1000);
		var second = new PcmSource(frames: 2);
		connection.Audio.Play(first);
		Assert.Equal(new PlaybackEvent.Started(first), await NextChange());

		connection.Audio.Play(second);

		Assert.True(first.IsDisposed);
		Assert.Equal(new PlaybackEvent.Started(second), await NextChange());
		Assert.Equal(new PlaybackEvent.Ended(second, TrackEndReason.Finished), await NextChange());
	}

	[Fact]
	public async Task StoppedSourceIsDisposedAndReportsNothingMore()
	{
		await Connect();
		var source = new PcmSource(frames: 1000);
		connection.Audio.Play(source);
		Assert.Equal(new PlaybackEvent.Started(source), await NextChange());

		connection.Audio.Stop();

		Assert.True(source.IsDisposed);
		var reads = source.Reads;
		await Task.Delay(100, TestContext.Current.CancellationToken);
		Assert.Equal(reads, source.Reads);
		Assert.False(changes.Reader.TryRead(out _));
	}

	[Fact]
	public async Task StopReturnsOnlyOnceTheReadOfTheSourceHasEnded()
	{
		await Connect();
		var source = new WaitingSource();
		connection.Audio.Play(source);
		Assert.Equal(new PlaybackEvent.Started(source), await NextChange());
		await source.Waits.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

		connection.Audio.Stop();

		Assert.True(source.IsDisposed);
		Assert.False(source.IsReading);
		var reads = source.Reads;
		await Task.Delay(100, TestContext.Current.CancellationToken);
		Assert.Equal(reads, source.Reads);
		Assert.False(changes.Reader.TryRead(out _));
	}

	[Fact]
	public async Task SourcePlaysAlsoWhileNotConnected()
	{
		var source = new PcmSource(frames: 2);

		connection.Audio.Play(source);

		Assert.Equal(new PlaybackEvent.Started(source), await NextChange());
		Assert.Equal(new PlaybackEvent.Ended(source, TrackEndReason.Finished), await NextChange());
	}

	[Fact]
	public async Task PausedSourceIsNotReadUntilItGoesOn()
	{
		await Connect();
		var source = new PcmSource(frames: 1000);
		connection.Audio.Play(source);
		Assert.Equal(new PlaybackEvent.Started(source), await NextChange());

		connection.Audio.Paused = true;

		// The frame that was being read when it paused may still be sent.
		await Task.Delay(50, TestContext.Current.CancellationToken);
		var reads = source.Reads;
		await Task.Delay(100, TestContext.Current.CancellationToken);
		Assert.Equal(reads, source.Reads);
		Assert.False(source.IsDisposed);

		connection.Audio.Paused = false;

		await Until(() => source.Reads > reads);
	}

	[Fact]
	public async Task NextSourceStartsUnpaused()
	{
		await Connect();
		connection.Audio.Play(new PcmSource(frames: 1000));
		connection.Audio.Paused = true;
		var next = new PcmSource(frames: 2);

		connection.Audio.Play(next);

		Assert.Equal(new PlaybackEvent.Started(next), await NextChangeAbout(next));
	}

	private async Task Connect()
	{
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(10));
		await connection.ConnectAsync(new ConnectionSettings(server.Address, "Music", null, Identity, null, null), timeout.Token);
	}

	private async Task<PlaybackEvent> NextChange() =>
		await changes.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(10));

	/// <summary>The next change about this source; changes of others are skipped.</summary>
	private async Task<PlaybackEvent> NextChangeAbout(IAudioSource source)
	{
		while (true)
			if (await NextChange() is var change && change.Source == source)
				return change;
	}

	private static async Task Until(Func<bool> condition)
	{
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		patience.CancelAfter(TimeSpan.FromSeconds(10));
		while (!condition())
			await Task.Delay(10, patience.Token);
	}

	public async ValueTask DisposeAsync()
	{
		connection.Audio.Stop();
		await connection.DisconnectAsync(TestContext.Current.CancellationToken);
		await server.DisposeAsync();
	}

	/// <summary>One frame, then waits for more until it is disposed, as ffmpeg does for a stream that stalls.</summary>
	private sealed class WaitingSource : IAudioSource
	{
		private readonly ManualResetEventSlim disposed = new();
		private readonly TaskCompletionSource waits = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private int reads;
		private volatile bool reading;

		public Task Waits => waits.Task;

		public int Reads => Volatile.Read(ref reads);

		public bool IsReading => reading;

		public bool IsDisposed => disposed.IsSet;

		public int Read(Span<byte> pcm)
		{
			reading = true;
			try
			{
				if (Interlocked.Increment(ref reads) == 1)
					return FrameBytes;
				waits.TrySetResult();
				disposed.Wait();
				// Like the output of a killed process, which takes a moment to close.
				Thread.Sleep(20);
				throw new MediaException(MediaProblem.StreamBroke, "The stream broke off.");
			}
			finally
			{
				reading = false;
			}
		}

		public void Dispose() => disposed.Set();
	}

	/// <summary>A tone of some frames, then the end or a break.</summary>
	private sealed class PcmSource(int frames, bool breaks = false) : IAudioSource
	{
		private long left = (long)frames * FrameBytes;
		private int reads;

		public int Reads => Volatile.Read(ref reads);

		public bool IsDisposed { get; private set; }

		public int Read(Span<byte> pcm)
		{
			Interlocked.Increment(ref reads);
			if (left == 0)
				return breaks ? throw new MediaException(MediaProblem.StreamBroke, "The stream broke off.") : 0;
			var count = (int)Math.Min(pcm.Length, left);
			for (var i = 0; i < count; i++)
				pcm[i] = (byte)(i * 7);
			left -= count;
			return count;
		}

		public void Dispose() => IsDisposed = true;
	}
}
