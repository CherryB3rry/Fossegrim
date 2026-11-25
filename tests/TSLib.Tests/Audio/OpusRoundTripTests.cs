using System.Diagnostics;
using System.Runtime.InteropServices;
using TSLib.Audio;
using TSLib.Audio.Opus;

namespace TSLib.Tests.Audio;

/// <summary>
/// Encodes a known signal and compares what comes out of the decoder with what went in.
/// </summary>
public class OpusRoundTripTests
{
	private const int SampleRate = 48_000;
	private const int FrameSamples = 960; // 20 ms
	private const int FrameCount = 100;
	private const double Amplitude = 8000;
	/// <summary>The encoder adds 6.5 ms of delay at 48 kHz (RFC 6716, section 2: 2.5 ms look-ahead + 4 ms).</summary>
	private const int DelaySamples = 312;
	/// <summary>The first frames are left out of the comparison, the codec needs them to settle.</summary>
	private const int SettleSamples = 10 * FrameSamples;

	[Fact]
	public void StereoMusicKeepsBothChannels()
	{
		var pcm = Interleave(Sine(440), Sine(1000));
		using var encoder = OpusEncoder.Create(SampleInfo.OpusMusic, Application.Audio);
		encoder.Bitrate = 96_000;
		using var decoder = OpusDecoder.Create(SampleInfo.OpusMusic);

		var decoded = RoundTrip(encoder, decoder, pcm);

		AssertSimilar(Sine(440), Channel(decoded, 0));
		AssertSimilar(Sine(1000), Channel(decoded, 1));
	}

	[Fact]
	public void NoNativeOpusLibraryIsLoaded()
	{
		using var encoder = OpusEncoder.Create(SampleInfo.OpusMusic, Application.Audio);
		using var decoder = OpusDecoder.Create(SampleInfo.OpusMusic);
		RoundTrip(encoder, decoder, Interleave(Sine(440), Sine(440)));

		using var process = Process.GetCurrentProcess();
		var nativeOpus = process.Modules.Cast<ProcessModule>()
			.Select(module => Path.GetFileName(module.FileName))
			.Where(name => name.StartsWith("libopus", StringComparison.OrdinalIgnoreCase)
				|| name.StartsWith("opus", StringComparison.OrdinalIgnoreCase));

		Assert.Empty(nativeOpus);
	}

	[Fact]
	public void MusicPassesThroughThePipes()
	{
		var decoded = PassThroughPipes(Codec.OpusMusic, 96_000, Interleave(Sine(440), Sine(1000)));

		AssertSimilar(Sine(440), Channel(decoded, 0));
		AssertSimilar(Sine(1000), Channel(decoded, 1));
	}

	[Fact]
	public void VoicePassesThroughThePipesAsStereo()
	{
		var decoded = PassThroughPipes(Codec.OpusVoice, 48_000, Sine(440));

		AssertTone(440, Channel(decoded, 0));
		AssertTone(440, Channel(decoded, 1));
	}

	[Theory]
	[InlineData(32_000)]
	[InlineData(48_000)]
	[InlineData(96_000)]
	public void EncodedSizeFollowsTheBitrate(int bitrate)
	{
		using var encoder = new EncoderPipe(Codec.OpusMusic) { Bitrate = bitrate };
		var sink = new Sink();
		encoder.OutStream = sink;

		encoder.Write(MemoryMarshal.AsBytes(Interleave(Sine(440), Sine(1000)).AsSpan()), null);

		const double seconds = (double)FrameCount * FrameSamples / SampleRate;
		Assert.Equal(bitrate, encoder.Bitrate);
		Assert.InRange(sink.Data.Count * 8 / seconds, bitrate * 0.85, bitrate * 1.15);
	}

	[Fact]
	public void DecoderContinuesAfterACorruptPacket()
	{
		using var encoder = OpusEncoder.Create(SampleInfo.OpusMusic, Application.Audio);
		using var decoder = OpusDecoder.Create(SampleInfo.OpusMusic);
		// Code 3 packet with zero frames, not allowed by RFC 6716, section 3.2.5.
		byte[] corrupt = [0xFF, 0x00];

		Assert.ThrowsAny<Exception>(() => decoder.Decode(corrupt, new byte[encoder.FrameByteCount(FrameSamples)]).Length);

		var decoded = RoundTrip(encoder, decoder, Interleave(Sine(440), Sine(440)));
		AssertSimilar(Sine(440), Channel(decoded, 0));
	}

	private static short[] PassThroughPipes(Codec codec, int bitrate, short[] pcm)
	{
		using var encoder = new EncoderPipe(codec) { Bitrate = bitrate };
		using var decoder = new DecoderPipe();
		var sink = new Sink();
		encoder.OutStream = decoder;
		decoder.OutStream = sink;

		// Chunks that do not line up with the encoder's frames.
		var input = MemoryMarshal.AsBytes(pcm.AsSpan());
		const int chunkSize = 1000;
		for (int pos = 0; pos < input.Length; pos += chunkSize)
			encoder.Write(input[pos..Math.Min(pos + chunkSize, input.Length)], new Meta());

		return MemoryMarshal.Cast<byte, short>(sink.Data.ToArray()).ToArray();
	}

	private static short[] RoundTrip(OpusEncoder encoder, OpusDecoder decoder, short[] pcm)
	{
		var input = MemoryMarshal.AsBytes(pcm.AsSpan());
		var packet = new byte[1275];
		var frame = new byte[encoder.FrameByteCount(FrameSamples)];
		var decoded = new List<byte>();
		for (int pos = 0; pos < input.Length; pos += frame.Length)
		{
			var encoded = encoder.Encode(input.Slice(pos, frame.Length), frame.Length, packet);
			decoded.AddRange(decoder.Decode(encoded, frame));
		}
		return MemoryMarshal.Cast<byte, short>(decoded.ToArray()).ToArray();
	}

	private static short[] Sine(double frequency) =>
		[.. Enumerable.Range(0, FrameCount * FrameSamples)
			.Select(i => (short)(Math.Sin(2 * Math.PI * frequency * i / SampleRate) * Amplitude))];

	private static short[] Interleave(short[] left, short[] right) =>
		[.. left.Zip(right).SelectMany(sample => new[] { sample.First, sample.Second })];

	private static short[] Channel(short[] stereo, int channel) =>
		[.. stereo.Where((_, i) => i % 2 == channel)];

	private static void AssertSimilar(short[] expected, short[] actual)
	{
		Assert.Equal(expected.Length, actual.Length);
		double signal = 0, error = 0;
		for (int i = SettleSamples; i < expected.Length; i++)
		{
			double difference = actual[i] - expected[i - DelaySamples];
			signal += (double)expected[i - DelaySamples] * expected[i - DelaySamples];
			error += difference * difference;
		}
		var signalToNoise = 10 * Math.Log10(signal / error);
		Assert.True(signalToNoise > 20, $"signal to noise ratio is {signalToNoise:F1} dB");
	}

	/// <summary>
	/// For voice, where Opus shifts the phase (as libopus does), so the waveforms do not match.
	/// </summary>
	private static void AssertTone(double frequency, short[] actual)
	{
		Assert.Equal(FrameCount * FrameSamples, actual.Length);
		double re = 0, im = 0, power = 0;
		for (int i = SettleSamples; i < actual.Length; i++)
		{
			var angle = 2 * Math.PI * frequency * i / SampleRate;
			re += actual[i] * Math.Cos(angle);
			im += actual[i] * Math.Sin(angle);
			power += (double)actual[i] * actual[i];
		}
		var samples = actual.Length - SettleSamples;
		var shareOfPower = 2 * (re * re + im * im) / samples / power;
		Assert.True(shareOfPower > 0.98, $"{shareOfPower:P1} of the power is at {frequency} Hz");
		Assert.InRange(Math.Sqrt(power / samples), Amplitude / Math.Sqrt(2) * 0.9, Amplitude / Math.Sqrt(2) * 1.1);
	}

	private sealed class Sink : IAudioPassiveConsumer
	{
		public bool Active => true;
		public List<byte> Data { get; } = [];
		public void Write(Span<byte> data, Meta? meta) => Data.AddRange(data);
	}
}
