using System.Collections.Immutable;
using System.Threading.Channels;
using Fossegrim.Core.Bots;

namespace Fossegrim.Server.Tests;

/// <summary>Stands for all voice servers. Every bot gets its own connection.</summary>
internal sealed class FakeVoice : IVoiceConnectionFactory
{
	private ImmutableList<FakeVoiceConnection> connections = [];

	/// <summary>The connections of all bots in the order the bots were created in.</summary>
	public IReadOnlyList<FakeVoiceConnection> Connections => connections;

	/// <summary>The connection of the only bot.</summary>
	public FakeVoiceConnection Connection => Assert.Single(connections);

	public IVoiceConnection Create()
	{
		var connection = new FakeVoiceConnection();
		ImmutableInterlocked.Update(ref connections, all => all.Add(connection));
		return connection;
	}
}

/// <summary>The test decides what happens to every attempt to connect.</summary>
internal sealed class FakeVoiceConnection : IVoiceConnection
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

	private readonly Channel<FakeConnectAttempt> attempts = Channel.CreateUnbounded<FakeConnectAttempt>();
	private readonly TaskCompletionSource disconnectHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly Channel<bool> departures = Channel.CreateUnbounded<bool>();

	public event Action<ConnectionEvent>? ConnectionChanged;

	public bool IsConnected { get; private set; }

	/// <summary>Whether an attempt to connect was started that the test did not take yet.</summary>
	public bool HasNextAttempt => attempts.Reader.TryPeek(out _);

	/// <summary>While set, leaving the server takes until this is completed.</summary>
	public TaskCompletionSource? HoldDisconnect { get; set; }

	/// <summary>Completes when leaving the server is held up.</summary>
	public Task DisconnectHeld => disconnectHeld.Task.WaitAsync(TestContext.Current.CancellationToken);

	/// <summary>While set, connecting blocks its caller, which a real connection must not do.</summary>
	public ManualResetEventSlim? BlockConnect { get; set; }

	/// <summary>The next attempt to connect, as soon as there is one.</summary>
	public async Task<FakeConnectAttempt> NextAttempt() =>
		await attempts.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(Patience);

	/// <summary>Completes when the bot has left the server after it was told to.</summary>
	public async Task Left() =>
		await departures.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(Patience);

	public void Lose(string reason, ConnectionFailure failure = ConnectionFailure.Transient)
	{
		IsConnected = false;
		ConnectionChanged?.Invoke(new ConnectionEvent.Lost(failure, reason));
	}

	/// <summary>Raises an event that no bot can handle, which makes the bot crash.</summary>
	public void Crash() => ConnectionChanged?.Invoke(null!);

	/// <summary>Someone moves the bot to another channel.</summary>
	public void Move(string channel) => ConnectionChanged?.Invoke(new ConnectionEvent.Moved(channel));

	public async Task<string?> ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken)
	{
		var attempt = new FakeConnectAttempt(settings, cancellationToken);
		attempts.Writer.TryWrite(attempt);
		BlockConnect?.Wait(CancellationToken.None);
		var channelProblem = await attempt.Result;
		IsConnected = true;
		return channelProblem;
	}

	public async Task DisconnectAsync(CancellationToken cancellationToken)
	{
		if (HoldDisconnect is { } hold)
		{
			var held = hold.Task.WaitAsync(cancellationToken);
			disconnectHeld.TrySetResult();
			await held.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
		IsConnected = false;
		departures.Writer.TryWrite(true);
	}
}

internal sealed class FakeConnectAttempt(ConnectionSettings settings, CancellationToken cancellation)
{
	private readonly TaskCompletionSource<string?> result = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public ConnectionSettings Settings => settings;

	public Task<string?> Result => result.Task.WaitAsync(cancellation);

	/// <param name="channelProblem">Why the bot is not in the channel of the settings.</param>
	public void Succeed(string? channelProblem = null) => result.TrySetResult(channelProblem);

	public void Fail(Exception exception) => result.TrySetException(exception);
}
