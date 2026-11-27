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

		await Released();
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

		await Released();
		Assert.True(source.IsDisposed);
		var reads = source.Reads;
		// Another source plays to its end; the stopped one is not read meanwhile and tells nothing.
		var next = new PcmSource(frames: 5);
		connection.Audio.Play(next);
		Assert.Equal(new PlaybackEvent.Started(next), await NextChange());
		Assert.Equal(new PlaybackEvent.Ended(next, TrackEndReason.Finished), await NextChange());
		Assert.Equal(reads, source.Reads);
	}

	[Fact]
	public async Task StopReturnsBeforeTheSourceIsDisposedAndItsReadHasEnded()
	{
		await Connect();
		var source = new WaitingSource { DisposeWaits = true };
		connection.Audio.Play(source);
		Assert.Equal(new PlaybackEvent.Started(source), await NextChange());
		await source.Waits.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

		await Task.Run(connection.Audio.Stop, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

		Assert.True(source.IsReading);
		source.FinishDisposing();
		await Released();
		Assert.True(source.IsDisposed);
		Assert.False(source.IsReading);
		Assert.Equal(2, source.Reads);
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
		var source = new GatedSource();
		connection.Audio.Play(source);
		source.Give();
		Assert.Equal(1, await source.Asked());
		Assert.Equal(new PlaybackEvent.Started(source), await NextChange());
		Assert.Equal(2, await source.Asked());

		connection.Audio.Paused = true;

		// The read under way when it paused ends with its frame; none begins after it.
		source.MustNotBeRead = true;
		source.Give(10);
		await source.Answered(2);
		source.MustNotBeRead = false;
		Assert.False(source.IsDisposed);

		connection.Audio.Paused = false;

		Assert.Equal(3, await source.Asked());
		Assert.False(source.WasReadWhenItMustNot);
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

	/// <summary>Waits until every source that was stopped or replaced is disposed and no read of it is under way.</summary>
	private Task Released() =>
		((TeamSpeakPlayback)connection.Audio).Released.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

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
		private readonly ManualResetEventSlim disposing = new();
		private readonly TaskCompletionSource waits = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private int reads;
		private volatile bool reading;

		public Task Waits => waits.Task;

		public int Reads => Volatile.Read(ref reads);

		public bool IsReading => reading;

		public bool IsDisposed => disposed.IsSet;

		/// <summary>Whether disposing waits for <see cref="FinishDisposing"/>, as killing a process waits for its end.</summary>
		public bool DisposeWaits { get; init; }

		public void FinishDisposing() => disposing.Set();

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

		public void Dispose()
		{
			if (DisposeWaits)
				disposing.Wait();
			disposed.Set();
		}
	}

	/// <summary>Gives a frame for each one the test hands over; a read waits for it until the source is disposed.</summary>
	private sealed class GatedSource : IAudioSource
	{
		private readonly SemaphoreSlim frames = new(0);
		private readonly CancellationTokenSource disposed = new();
		private readonly Channel<int> asked = Channel.CreateUnbounded<int>();
		private readonly Channel<int> answered = Channel.CreateUnbounded<int>();
		private int reads;

		/// <summary>While set, a read that begins is noted in <see cref="WasReadWhenItMustNot"/>.</summary>
		public volatile bool MustNotBeRead;

		public bool WasReadWhenItMustNot { get; private set; }

		public bool IsDisposed => disposed.IsCancellationRequested;

		public void Give(int count = 1) => frames.Release(count);

		/// <summary>The number of the next read that began.</summary>
		public async Task<int> Asked() =>
			await asked.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(10));

		/// <summary>Waits until this read has returned its frame.</summary>
		public async Task Answered(int read)
		{
			while (await answered.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(10)) != read)
			{
			}
		}

		public int Read(Span<byte> pcm)
		{
			if (MustNotBeRead)
				WasReadWhenItMustNot = true;
			var number = Interlocked.Increment(ref reads);
			asked.Writer.TryWrite(number);
			frames.Wait(disposed.Token);
			var count = Math.Min(pcm.Length, FrameBytes);
			pcm[..count].Fill(7);
			answered.Writer.TryWrite(number);
			return count;
		}

		public void Dispose() => disposed.Cancel();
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
