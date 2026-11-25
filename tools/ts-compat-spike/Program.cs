// Ticket 01: TS6 compatibility spike.
//
// Two TSLib full clients connect to one server, meet in one channel, exchange a chat
// message in both directions, and client A streams three seconds of Opus audio that
// client B must receive. Every step is reported as PASS or FAIL with the server's error,
// or as INFO for observations that do not decide the result.
//
// Usage: dotnet run --project tools/ts-compat-spike -- <host:port> [--verbose]

using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using TSLib;
using TSLib.Audio;
using TSLib.Audio.Opus;
using TSLib.Full;
using TSLib.Full.Book;
using TSLib.Helper;
using TSLib.Messages;
using TSLib.Scheduler;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

if (args.Length < 1)
{
	Console.Error.WriteLine("Usage: TsCompatSpike <host:port> [--verbose]");
	return 2;
}

var address = args[0];
// Disposed last, because the console logger writes its remaining lines on dispose.
using var loggerFactory = CreateLoggerFactory(verbose: args.Contains("--verbose"));
TsLogging.LoggerFactory = loggerFactory;

var report = new Report();
var connectTimeout = TimeSpan.FromSeconds(20);

using var clientA = new SpikeClient("SpikeA", logId: 1);
using var clientB = new SpikeClient("SpikeB", logId: 2);
SpikeClient[] both = [clientA, clientB];

Console.WriteLine($"Target: {address}");

// 1. Connect
foreach (var client in both)
{
	var error = await client.Connect(address, connectTimeout);
	report.Add($"{client.Name} connect", error is null,
		error ?? $"clid={client.ClientId}, server {client.ServerVersion} on {client.ServerPlatform}");
}
if (!clientA.Connected || !clientB.Connected)
	return report.PrintSummary();

// 2. Join a channel: A creates a temporary channel, B moves into it.
//    If the guest group may not create channels, both meet in A's current channel instead.
var (channelId, createError) = await clientA.CreateTemporaryChannel("Fossegrim spike");
report.Info("SpikeA create temporary channel",
	createError is null ? $"created cid={channelId}" : $"not allowed ({createError}), using own channel");
channelId ??= await clientA.CurrentChannel();
if (channelId is not { } targetChannel)
{
	report.Add("Find a channel", false, "own channel unknown");
	return report.PrintSummary();
}
foreach (var client in both)
{
	var (moved, error) = await client.JoinChannel(targetChannel);
	report.Add($"{client.Name} join channel {targetChannel}", error is null,
		error ?? (moved ? "moved in" : "already in it, no move sent"));
}

// 3. Chat in both directions
await ReportChat(clientA, clientB);
await ReportChat(clientB, clientA);

// 4. Audio: A sends Opus music frames. B must receive every one of them, from A, as Opus music.
var framesSent = await clientA.SendSine(TimeSpan.FromSeconds(3));
await Task.Delay(TimeSpan.FromSeconds(1));
var voice = clientB.ReceivedVoice();
var fromA = voice.Where(p => p.Sender == clientA.ClientId.Value).ToList();
var distinctFromA = fromA.Select(p => p.PacketId).Distinct().Count();
var codecs = string.Join(", ", fromA.Select(p => p.Codec).Distinct());
report.Add("Audio A -> B",
	distinctFromA == framesSent && fromA.All(p => p.Codec == Codec.OpusMusic),
	$"sent {framesSent} frames; received {voice.Count} voice packets, {fromA.Count} from SpikeA "
	+ $"(clid {clientA.ClientId}), {distinctFromA} distinct, codec {(codecs.Length > 0 ? codecs : "none")}");

foreach (var client in both)
{
	if (!await client.Disconnect())
		report.Info($"{client.Name} disconnect", "no confirmation within 5 s");
}
return report.PrintSummary();

async Task ReportChat(SpikeClient from, SpikeClient to)
{
	var token = $"fossegrim-spike {Guid.NewGuid():N}";
	var arrived = to.ExpectMessage(token);
	var error = await from.SendChannelMessage(token);
	if (error is null && await Task.WhenAny(arrived, Task.Delay(TimeSpan.FromSeconds(5))) != arrived)
		error = "message did not arrive within 5 s";
	report.Add($"Chat {from.Name} -> {to.Name}", error is null, error ?? "received");
}

// One line per entry: diff-fields.py reads the log line by line.
static ILoggerFactory CreateLoggerFactory(bool verbose) => LoggerFactory.Create(builder => builder
	.SetMinimumLevel(verbose ? LogLevel.Trace : LogLevel.Warning)
	.AddSimpleConsole(options =>
	{
		options.SingleLine = true;
		options.TimestampFormat = "HH:mm:ss.fff ";
		options.ColorBehavior = LoggerColorBehavior.Disabled;
	}));

/// <summary>One received voice packet: [voice packet id (2), sender client id (2), codec (1), data].</summary>
readonly record struct VoicePacket(ushort PacketId, ushort Sender, Codec Codec);

/// <summary>
/// One TSLib full client. All TSLib calls run on the client's own scheduler thread,
/// except <see cref="SendSine"/>, which sends audio from the caller's thread the same
/// way TSLib's audio pipeline does.
/// </summary>
sealed class SpikeClient : IDisposable, IAudioPassiveConsumer
{
	private readonly DedicatedTaskScheduler scheduler;
	private readonly TsFullClient client;
	private readonly Lock gate = new();
	private readonly List<VoicePacket> voice = [];
	private TaskCompletionSource? messageWait;
	private string? expectedMessage;
	private volatile string? disconnectReason;

	public string Name { get; }
	public ClientId ClientId => client.ClientId;
	public bool Connected => client.Connected;
	public string ServerVersion { get; private set; } = "?";
	public string ServerPlatform { get; private set; } = "?";

	/// <param name="logId">Id that TSLib puts into its log lines for this client.</param>
	public SpikeClient(string name, int logId)
	{
		Name = name;
		scheduler = new DedicatedTaskScheduler(new Id(logId));
		client = new TsFullClient(scheduler);
		client.OutStream = this;
		client.OnEachInitServer += (_, init) =>
		{
			ServerVersion = init.Version;
			ServerPlatform = init.Platform;
		};
		client.OnEachTextMessage += (_, msg) =>
		{
			lock (gate)
			{
				if (msg.Message == expectedMessage)
					messageWait?.TrySetResult();
			}
		};
		client.OnDisconnected += (_, e) =>
			disconnectReason = $"{e.ExitReason}" + (e.Error is { } err ? $" ({err.ErrorFormat()})" : "");
		client.OnErrorEvent += (_, err) =>
			Console.WriteLine($"  [{Name}] server error event: {err.ErrorFormat()}");
	}

	public async Task<string?> Connect(string address, TimeSpan timeout)
	{
		var identity = IdentityData.GenerateNewIdentity(8);
		var data = new ConnectionDataFull(address, identity, username: Name);
		var connect = scheduler.InvokeAsync(() => client.Connect(data));
		var error = await Task.WhenAny(connect, Task.Delay(timeout)) == connect
			? ErrorOf(await connect)
			: $"no answer within {timeout.TotalSeconds:0} s";
		return error is null ? null : error + (disconnectReason is { } reason ? $", disconnect reason {reason}" : "");
	}

	public Task<(ChannelId?, string?)> CreateTemporaryChannel(string name) => scheduler.InvokeAsync(async () =>
	{
		var result = await client.ChannelCreate($"{name} {Environment.TickCount64 % 10000}", type: ChannelType.Temporary);
		return result.Get(out var created, out var error)
			? ((ChannelId?)created.ChannelId, (string?)null)
			: (null, error.ErrorFormat());
	});

	public Task<ChannelId?> CurrentChannel() =>
		scheduler.Invoke(() => client.Book.OwnClient?.Channel);

	/// <returns>Whether a move was sent, and the server's error if it failed.</returns>
	public Task<(bool Moved, string? Error)> JoinChannel(ChannelId channel) => scheduler.InvokeAsync(async () =>
	{
		if (client.Book.OwnClient?.Channel == channel)
			return (false, (string?)null);
		return (true, ErrorOf(await client.ClientMove(client.ClientId, channel)));
	});

	public Task ExpectMessage(string message)
	{
		lock (gate)
		{
			expectedMessage = message;
			messageWait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			return messageWait.Task;
		}
	}

	public Task<string?> SendChannelMessage(string message) => scheduler.InvokeAsync(async () =>
		ErrorOf(await client.SendChannelMessage(message)));

	/// <summary>Streams a 440 Hz sine as 20 ms Opus music frames (48 kHz stereo).</summary>
	/// <returns>The number of frames sent.</returns>
	public async Task<int> SendSine(TimeSpan length)
	{
		const int sampleRate = 48000, channels = 2, frameSamples = 960;
		using var encoder = OpusEncoder.Create(sampleRate, channels, Application.Audio);
		var pcm = new byte[frameSamples * channels * 2];
		var encoded = new byte[4000];
		var frames = (int)(length.TotalMilliseconds / 20);
		using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
		long sample = 0;
		for (int i = 0; i < frames; i++)
		{
			for (int s = 0; s < frameSamples; s++, sample++)
			{
				var value = (short)(Math.Sin(2 * Math.PI * 440 * sample / sampleRate) * 8000);
				for (int ch = 0; ch < channels; ch++)
				{
					pcm[(s * channels + ch) * 2] = (byte)value;
					pcm[(s * channels + ch) * 2 + 1] = (byte)(value >> 8);
				}
			}
			client.SendAudio(encoder.Encode(pcm, pcm.Length, encoded), Codec.OpusMusic);
			await timer.WaitForNextTickAsync();
		}
		return frames;
	}

	public List<VoicePacket> ReceivedVoice()
	{
		lock (gate)
			return [.. voice];
	}

	/// <returns>False if the server did not confirm the disconnect within 5 s.</returns>
	public async Task<bool> Disconnect()
	{
		var disconnect = scheduler.InvokeAsync(() => client.Disconnect());
		return await Task.WhenAny(disconnect, Task.Delay(TimeSpan.FromSeconds(5))) == disconnect;
	}

	bool IAudioPassiveConsumer.Active => true;
	void IAudioPassiveConsumer.Write(Span<byte> data, Meta? meta)
	{
		if (data.Length < 5)
			return;
		var packet = new VoicePacket(
			PacketId: (ushort)(data[0] << 8 | data[1]),
			Sender: (ushort)(data[2] << 8 | data[3]),
			Codec: (Codec)data[4]);
		lock (gate)
			voice.Add(packet);
	}

	private static string? ErrorOf(E<CommandError> result) =>
		result.GetOk(out var error) ? null : error.ErrorFormat();

	public void Dispose()
	{
		client.Dispose();
		scheduler.Dispose();
	}
}

sealed class Report
{
	private readonly List<(string Step, bool? Ok, string Detail)> rows = [];
	private readonly Stopwatch watch = Stopwatch.StartNew();

	public void Add(string step, bool ok, string detail)
	{
		rows.Add((step, ok, detail));
		Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {step}: {detail}");
	}

	/// <summary>Records an observation that does not decide PASS or FAIL.</summary>
	public void Info(string step, string detail)
	{
		rows.Add((step, null, detail));
		Console.WriteLine($"[INFO] {step}: {detail}");
	}

	/// <summary>Prints all steps and returns the exit code: 0 if no step failed, else 1.</summary>
	public int PrintSummary()
	{
		Console.WriteLine();
		Console.WriteLine($"Summary after {watch.Elapsed.TotalSeconds:0.0} s:");
		foreach (var (step, ok, detail) in rows)
			Console.WriteLine($"  {ok switch { true => "PASS", false => "FAIL", null => "INFO" }}  {step} — {detail}");
		return rows.All(r => r.Ok != false) ? 0 : 1;
	}
}
