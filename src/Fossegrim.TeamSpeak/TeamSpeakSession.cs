using Fossegrim.Core.Bots;
using TSLib;
using TSLib.Full;
using TSLib.Helper;
using TSLib.Messages;
using TSLib.Scheduler;

namespace Fossegrim.TeamSpeak;

/// <summary>One TSLib client for one connection, with the thread all its calls have to run on.</summary>
internal sealed class TeamSpeakSession
{
	private readonly DedicatedTaskScheduler scheduler = new(Id.Null);
	private readonly TsFullClient client;
	private readonly TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly TaskCompletionSource<string> ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly Action<string> lost;

	private readonly Lock gate = new();

	// From being connected until being closed. Guarded by the gate.
	private bool reportsLoss;

	/// <param name="lost">Called with the reason when an established connection ends by itself.</param>
	public TeamSpeakSession(Action<string> lost)
	{
		this.lost = lost;
		client = new TsFullClient(scheduler);
		client.OnDisconnected += (_, e) => OnEnded(ReasonFor(e));
		// The server announces the own client last, when it is in its channel.
		client.OnEachClientEnterView += (_, e) =>
		{
			if (e.ClientId == client.ClientId)
				entered.TrySetResult();
		};
	}

	/// <exception cref="VoiceConnectionException">The server refused the connection or is gone.</exception>
	public async Task ConnectAsync(ConnectionDataFull data, CancellationToken cancellationToken)
	{
		_ = scheduler.InvokeAsync(() => StartAsync(data));
		await Task.WhenAny(entered.Task, ended.Task).WaitAsync(cancellationToken);
		lock (gate)
		{
			if (!ended.Task.IsCompleted)
			{
				reportsLoss = true;
				return;
			}
		}
		throw new VoiceConnectionException(await ended.Task);
	}

	/// <summary>Leaves the server and frees everything. Cancelling means not to wait for the server.</summary>
	public async Task CloseAsync(CancellationToken cancellationToken)
	{
		lock (gate)
			reportsLoss = false;
		await scheduler.InvokeAsync(() => client.Disconnect())
			.WaitAsync(cancellationToken)
			.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		client.Dispose();
		scheduler.Dispose();
	}

	/// <summary>
	/// Reports errors that occur before anything was sent. TSLib does not complete the task when the server
	/// refuses the connection; then there is only the event.
	/// </summary>
	private async Task StartAsync(ConnectionDataFull data)
	{
		try
		{
			if (!(await client.Connect(data)).GetOk(out var error))
				OnEnded(TextOf(error));
		}
		catch (Exception e)
		{
			OnEnded($"Unexpected error ({e.GetType().Name}).");
		}
	}

	private void OnEnded(string reason)
	{
		lock (gate)
		{
			if (!ended.TrySetResult(reason) || !reportsLoss)
				return;
		}
		lost(reason);
	}

	private static string ReasonFor(DisconnectEventArgs e) => e switch
	{
		{ Error: { } error } => TextOf(error),
		{ ExitReason: Reason.Timeout } => "The server does not answer.",
		{ ExitReason: Reason.SocketError } => "The server cannot be reached.",
		{ ExitReason: Reason.KickedFromServer } => "The bot was kicked from the server.",
		{ ExitReason: Reason.Banned } => "The bot was banned from the server.",
		{ ExitReason: Reason.ServerStopped or Reason.ServerShutdown } => "The server was stopped.",
		_ => "The server closed the connection.",
	};

	private static string TextOf(CommandError error) =>
		string.IsNullOrEmpty(error.ExtraMessage) ? error.Message : $"{error.Message} ({error.ExtraMessage})";
}
