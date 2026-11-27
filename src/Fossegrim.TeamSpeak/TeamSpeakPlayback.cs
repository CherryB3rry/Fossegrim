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

	/// <summary>Where the encoded audio goes; <c>null</c> while not connected, when it is dropped.</summary>
	public Action<ReadOnlySpan<byte>, Codec>? Target
	{
		set => sink.Target = value is null ? null : new VoiceTarget(value);
	}

	public void Play(IAudioSource source)
	{
		Track? previous;
		lock (gate)
		{
			previous = current;
			current = new Track(source, change => Changed?.Invoke(change));
			timer ??= new PreciseTimedPipe(encoder.SampleInfo, Id.Null) { ReadBufferSize = encoder.PacketSize, OutStream = volume };
			timer.InStream = current;
			timer.AudioTimer.Reset();
			timer.Paused = false;
		}
		previous?.Stop();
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
				timer?.Paused = value;
		}
	}

	public void Stop()
	{
		Track? stopped;
		PreciseTimedPipe? stoppedTimer;
		lock (gate)
		{
			stopped = current;
			stoppedTimer = timer;
			current = null;
			timer = null;
		}
		stopped?.Stop();
		if (stoppedTimer is not null)
		{
			stoppedTimer.Paused = true;
			// Waits for its thread to end, which may take one frame.
			_ = Task.Run(stoppedTimer.Dispose);
		}
	}

	/// <summary>One source as the timer reads it. Read on the thread of the timer only.</summary>
	/// <summary>
	/// One source as the timer reads it. Read on the thread of the timer only. Once stopped, it is never read again and
	/// reports nothing more.
	/// </summary>
	private sealed class Track(IAudioSource source, Action<PlaybackEvent> changed) : IAudioPassiveProducer
	{
		/// <summary>How long stopping waits for a read that does not end when its source is disposed.</summary>
		private static readonly TimeSpan ReadEndTimeout = TimeSpan.FromSeconds(1);

		// Guards stopped and reading; waited on for the end of a read.
		private readonly object gate = new();
		private bool stopped;
		private bool reading;

		// Used on the thread of the timer only.
		private bool started;
		private bool ended;
		private long sent;

		public int Read(Span<byte> data, out Meta? meta)
		{
			meta = null;
			lock (gate)
			{
				if (stopped || ended)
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
					Monitor.PulseAll(gate);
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
		/// Disposes the source, which ends a read that waits for it, such as one of a stalled ffmpeg, and waits for that read
		/// to end; usually it has already.
		/// </summary>
		public void Stop()
		{
			lock (gate)
				stopped = true;
			source.Dispose();
			lock (gate)
			{
				var deadline = Environment.TickCount64 + (long)ReadEndTimeout.TotalMilliseconds;
				while (reading && Environment.TickCount64 < deadline)
					Monitor.Wait(gate, TimeSpan.FromMilliseconds(Math.Max(1, deadline - Environment.TickCount64)));
			}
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
