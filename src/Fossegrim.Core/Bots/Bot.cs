using System.Threading.Channels;

namespace Fossegrim.Core.Bots;

/// <summary>
/// One bot as an actor: its loop handles one message at a time, and nothing else changes the state of the bot.
/// The loop never waits; slow work runs beside it and reports back with a message.
/// </summary>
internal sealed class Bot
{
	private const int MailboxCapacity = 1000;
	private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(5);
	private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan DisconnectTimeout = TimeSpan.FromSeconds(5);

	private readonly Action<BotConfiguration> store;
	private readonly IVoiceConnection voice;
	private readonly IBotEventSink events;
	private readonly TimeProvider time;
	private readonly Channel<BotMessage> mailbox = Channel.CreateBounded<BotMessage>(
		new BoundedChannelOptions(MailboxCapacity) { SingleReader = true });
	private readonly CancellationTokenSource stopping = new();
	private readonly Task loop;

	// Written by the loop only. Everyone may read the current ones, because the objects never change.
	private volatile BotState state;
	private volatile BotConfiguration configuration;

	// The last change of the configuration that was started, and the configuration it leads to. The next change waits for it.
	private Task<BotConfiguration> configuring;

	// The attempt the state is about; null when the bot is not connected and does not try to.
	private ConnectionAttempt? attempt;

	// The last thing that was started on the voice connection. It never fails, and the next thing waits for it.
	private Task voiceWork = Task.CompletedTask;

	// The attempt whose connection the voice connection currently raises events about.
	private volatile ConnectionAttempt? openAttempt;

	/// <param name="store">Stores a changed configuration. May take its time.</param>
	public Bot(Guid id, BotConfiguration configuration, Action<BotConfiguration> store, IVoiceConnection voice,
		IBotEventSink events, TimeProvider time)
	{
		Id = id;
		this.configuration = configuration;
		this.store = store;
		this.voice = voice;
		this.events = events;
		this.time = time;
		configuring = Task.FromResult(configuration);
		state = new BotState(id, 1, configuration.Settings.Nickname, new BotConnection(ConnectionState.Stopped));
		voice.ConnectionChanged += OnConnectionChanged;
		loop = Task.Run(RunAsync);
	}

	public Guid Id { get; }

	public BotState State => state;

	public BotConfiguration Configuration => configuration;

	public Task<Result<BotState>> Connect() => Ask(new BotMessage.Connect());

	public Task<Result<BotState>> Disconnect() => Ask(new BotMessage.Disconnect());

	/// <summary>Takes effect with the next connection.</summary>
	public Task<Result<BotConfiguration>> Configure(Func<BotConfiguration, BotConfiguration> change) =>
		Ask(new BotMessage.Configure(change));

	/// <summary>Leaves the server and ends the loop. The bot is of no use afterwards.</summary>
	public async Task StopAsync()
	{
		mailbox.Writer.TryComplete();
		await stopping.CancelAsync();
		await loop;
	}

	private async Task<Result<T>> Ask<T>(BotMessage.Command<T> command)
	{
		if (!mailbox.Writer.TryWrite(command))
			return Refusal.MailboxFull;
		try
		{
			return await command.Reply.Task.WaitAsync(ReplyTimeout, time);
		}
		catch (TimeoutException)
		{
			return Refusal.NoAnswer;
		}
	}

	/// <summary>For everything that must not get lost. Waits for room in the mailbox, so never for the loop itself to wait on.</summary>
	private async Task Post(BotMessage message)
	{
		try
		{
			await mailbox.Writer.WriteAsync(message);
		}
		catch (ChannelClosedException)
		{
			// The bot is stopping.
		}
	}

	private async Task RunAsync()
	{
		try
		{
			await foreach (var message in mailbox.Reader.ReadAllAsync(stopping.Token))
				HandleSafely(message);
		}
		catch (OperationCanceledException) when (stopping.IsCancellationRequested)
		{
			// Asked to stop.
		}
		EndConnection(new BotConnection(ConnectionState.Stopped));
		await voiceWork;
		await configuring;
	}

	private void HandleSafely(BotMessage message)
	{
		try
		{
			Handle(message);
		}
		catch (Exception e)
		{
			message.Fail(e);
		}
	}

	private void Handle(BotMessage message)
	{
		switch (message)
		{
		case BotMessage.Connect connect:
			if (attempt is null)
				StartConnection();
			connect.Reply.SetResult(state);
			break;

		case BotMessage.Disconnect disconnect:
			EndConnection(new BotConnection(ConnectionState.Stopped));
			disconnect.Reply.SetResult(state);
			break;

		case BotMessage.Configure configure:
			configuring = ConfigureAsync(configuring, configure);
			break;

		case BotMessage.Configured(var changed, var command):
			Change(changed);
			command.Reply.SetResult(changed);
			break;

		case BotMessage.Connected(var connected) when connected == attempt:
			Change(state with { Connection = new BotConnection(ConnectionState.Connected) });
			break;

		case BotMessage.ConnectionEnded(var ended, var reason) when ended == attempt:
			EndConnection(new BotConnection(ConnectionState.Failed, reason));
			break;
		}
	}

	private void StartConnection()
	{
		attempt = new ConnectionAttempt();
		Change(state with { Connection = new BotConnection(ConnectionState.Connecting) });
		voiceWork = ConnectAsync(voiceWork, attempt, configuration);
	}

	/// <summary>Makes sure that nothing is left of the connection, whatever state it was in.</summary>
	private void EndConnection(BotConnection next)
	{
		attempt?.Cancel();
		attempt = null;
		Change(state with { Connection = next });
		voiceWork = DisconnectAsync(voiceWork);
	}

	/// <summary>The only place where the state changes.</summary>
	private void Change(BotState next)
	{
		if (next == state)
			return;
		state = next with { Version = state.Version + 1 };
		events.Publish(new BotEvent.StateChanged(state));
	}

	/// <summary>The only place where the configuration changes. It counts as a change of the state version too.</summary>
	private void Change(BotConfiguration next)
	{
		configuration = next;
		state = state with { Version = state.Version + 1 };
		events.Publish(new BotEvent.SettingsChanged(Id, state.Version, next));
		Change(state with { Nickname = next.Settings.Nickname });
	}

	private async Task<BotConfiguration> ConfigureAsync(Task<BotConfiguration> previous, BotMessage.Configure command)
	{
		var before = await previous;
		try
		{
			var after = command.Change(before);
			await Task.Run(() => store(after));
			await Post(new BotMessage.Configured(after, command));
			return after;
		}
		catch (Exception e)
		{
			command.Fail(e);
			return before;
		}
	}

	private async Task ConnectAsync(Task previous, ConnectionAttempt current, BotConfiguration target)
	{
		await previous;
		using var timeout = new CancellationTokenSource(ConnectTimeout, time);
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, current.Cancelled);
		try
		{
			var (settings, secrets) = target;
			if (secrets.Identity is not { } identity)
				throw new VoiceConnectionException("The bot has no identity.");
			openAttempt = current;
			await voice.ConnectAsync(
				new ConnectionSettings(settings.ServerAddress, settings.Nickname, settings.Channel,
					identity, secrets.ServerPassword, secrets.ChannelPassword),
				cancellation.Token);
			await Post(new BotMessage.Connected(current));
		}
		catch (VoiceConnectionException e)
		{
			await Post(new BotMessage.ConnectionEnded(current, e.Message));
		}
		catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
		{
			await Post(new BotMessage.ConnectionEnded(current, "The server did not answer in time."));
		}
		catch (Exception e)
		{
			await Post(new BotMessage.ConnectionEnded(current, $"Unexpected error ({e.GetType().Name})."));
		}
	}

	private async Task DisconnectAsync(Task previous)
	{
		await previous;
		using var timeout = new CancellationTokenSource(DisconnectTimeout, time);
		try
		{
			await voice.DisconnectAsync(timeout.Token);
		}
		catch (Exception)
		{
			// There is nothing more to do about a connection that does not close.
		}
	}

	private void OnConnectionChanged(ConnectionEvent change)
	{
		if (openAttempt is { } current && change is ConnectionEvent.Lost(var reason))
			_ = Post(new BotMessage.ConnectionEnded(current, reason));
	}
}
