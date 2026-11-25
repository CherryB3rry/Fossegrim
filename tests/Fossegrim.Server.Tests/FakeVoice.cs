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
	public ValueTask<FakeConnectAttempt> NextAttempt() => attempts.Reader.ReadAsync(TestContext.Current.CancellationToken);

	/// <summary>Completes when the bot has left the server after it was told to.</summary>
	public async Task Left() => await departures.Reader.ReadAsync(TestContext.Current.CancellationToken);

	public void Lose(string reason)
	{
		IsConnected = false;
		ConnectionChanged?.Invoke(new ConnectionEvent.Lost(reason));
	}

	public async Task ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken)
	{
		var attempt = new FakeConnectAttempt(settings, cancellationToken);
		attempts.Writer.TryWrite(attempt);
		BlockConnect?.Wait(CancellationToken.None);
		await attempt.Result;
		IsConnected = true;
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
	private readonly TaskCompletionSource result = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public ConnectionSettings Settings => settings;

	public Task Result => result.Task.WaitAsync(cancellation);

	public void Succeed() => result.TrySetResult();

	public void Fail(Exception exception) => result.TrySetException(exception);
}
