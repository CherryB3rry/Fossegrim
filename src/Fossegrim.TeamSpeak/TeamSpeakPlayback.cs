using Fossegrim.Core.Media;
using TSLib;
using TSLib.Audio;
using TSLib.Helper;

namespace Fossegrim.TeamSpeak;

/// <summary>
/// The audio pipeline of one bot, built from TSLib's pipes: a timer on its own thread reads 20 ms of PCM from the current
/// source, makes it as loud as the volume says, encodes it with Opus and hands it to the connection, whichever one is open.
/// </summary>
internal sealed class TeamSpeakPlayback : IAudioPlayback
{
	private const int Bitrate = 48_000;

	/// <summary>48 kHz, 16-bit stereo.</summary>
	private const int BytesPerSecond = 48_000 * 2 * 2;

	private readonly Lock gate = new();
	private readonly EncoderPipe encoder = new(Codec.OpusMusic) { Bitrate = Bitrate };
	private readonly VolumePipe volume = new();
	private readonly VoiceSink sink = new();

	// Both guarded by the gate. The timer runs only while there is something to play.
	private Track? current;
	private PreciseTimedPipe? timer;

	public TeamSpeakPlayback()
	{
		volume.OutStream = encoder;
		encoder.OutStream = sink;
	}

	public event Action<PlaybackEvent>? Changed;

	/// <summary>
	/// Done once every source that was stopped or replaced is disposed and no read of it is under way. Stopping does not
	/// wait for it.
	/// </summary>
	internal Task Released
	{
		get
		{
			lock (gate)
				return released;
		}
	}

	// Guarded by the gate.
	private Task released = Task.CompletedTask;

	/// <summary>Where the encoded audio goes; <c>null</c> while not connected, when it is dropped.</summary>
	public Action<ReadOnlySpan<byte>, Codec>? Target
	{
		set => sink.Target = value is null ? null : new VoiceTarget(value);
	}

	public void Play(IAudioSource source)
	{
		lock (gate)
		{
			Release(current);
			current = new Track(source, change => Changed?.Invoke(change));
			timer ??= new PreciseTimedPipe(encoder.SampleInfo, Id.Null) { ReadBufferSize = encoder.PacketSize, OutStream = volume };
			timer.InStream = current;
			timer.AudioTimer.Reset();
			timer.Paused = false;
		}
	}

	/// <summary>Read by the timer for each frame.</summary>
	public int Volume
	{
		set => volume.Volume = Loudness.FactorOf(value);
	}

	public bool Paused
	{
		set
		{
			lock (gate)
			{
				current?.Paused = value;
				timer?.Paused = value;
			}
		}
	}

	public void Stop()
	{
		PreciseTimedPipe? stoppedTimer;
		lock (gate)
		{
			Release(current);
			stoppedTimer = timer;
			current = null;
			timer = null;
		}
		if (stoppedTimer is not null)
		{
			stoppedTimer.Paused = true;
			// Waits for its thread to end, which may take one frame.
			_ = Task.Run(stoppedTimer.Dispose);
		}
	}

	/// <summary>Stops the track at once; it is released in the background.</summary>
	private void Release(Track? track)
	{
		if (track is null)
			return;
		var before = released;
		var after = track.Stop();
		released = Task.WhenAll(before, after);
	}

	/// <summary>
	/// One source as the timer reads it. Read on the thread of the timer only. Once stopped, no read of it begins and it
	/// reports nothing more; it is disposed in the background, which also ends a read under way.
	/// </summary>
	private sealed class Track(IAudioSource source, Action<PlaybackEvent> changed) : IAudioPassiveProducer
	{
		// Guards stopped, paused and reading.
		private readonly Lock gate = new();
		private readonly TaskCompletionSource readsEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private bool stopped;
		private bool paused;
		private bool reading;

		// Used on the thread of the timer only.
		private bool started;
		private bool ended;
		private long sent;

		/// <summary>No read begins while paused; the one under way may still end with audio.</summary>
		public bool Paused
		{
			set
			{
				lock (gate)
					paused = value;
			}
		}

		public int Read(Span<byte> data, out Meta? meta)
		{
			meta = null;
			lock (gate)
			{
				if (stopped || paused || ended)
					return 0;
				reading = true;
			}
			try
			{
				return ReadSource(data);
			}
			finally
			{
				lock (gate)
				{
					reading = false;
					if (stopped)
						readsEnded.TrySetResult();
				}
			}
		}

		private int ReadSource(Span<byte> data)
		{
			int read;
			var reason = TrackEndReason.Finished;
			try
			{
				read = source.Read(data);
			}
			catch (Exception)
			{
				read = 0;
				reason = TrackEndReason.Error;
			}
			if (read > 0)
			{
				if (!started)
				{
					started = true;
					Report(new PlaybackEvent.Started(source));
				}
				var seconds = sent / BytesPerSecond;
				sent += read;
				if (sent / BytesPerSecond > seconds)
					Report(new PlaybackEvent.Progressed(source, TimeSpan.FromSeconds(sent / BytesPerSecond)));
				return read;
			}
			ended = true;
			source.Dispose();
			Report(new PlaybackEvent.Ended(source, reason));
			return 0;
		}

		/// <summary>
		/// Lets no read begin and returns at once. In the background it disposes the source, which ends a read that waits
		/// for it, such as one of a stalled ffmpeg; the task is done once that read has ended too.
		/// </summary>
		public Task Stop()
		{
			lock (gate)
			{
				stopped = true;
				if (!reading)
					readsEnded.TrySetResult();
			}
			return Task.Run(async () =>
			{
				source.Dispose();
				await readsEnded.Task;
			});
		}

		private void Report(PlaybackEvent change)
		{
			lock (gate)
			{
				if (!stopped)
					changed(change);
			}
		}
	}

	private sealed record VoiceTarget(Action<ReadOnlySpan<byte>, Codec> Send);

	/// <summary>Hands each encoded packet to the open connection.</summary>
	private sealed class VoiceSink : IAudioPassiveConsumer
	{
		public volatile VoiceTarget? Target;

		public bool Active => true;

		public void Write(Span<byte> data, Meta? meta)
		{
			if (Target is { } target && meta?.Codec is { } codec)
				target.Send(data, codec);
		}
	}
}
