using System.Globalization;
using Fossegrim.Core;
using Fossegrim.Core.Bots;

namespace Fossegrim.Server.Chat;

/// <summary>
/// The chat commands of TeamSpeak users: turns each into the same use case as the API, and decides where the answer goes.
/// Answers that come later, such as what was added, the bot gives by itself. Anything that is not a known command is ignored.
/// </summary>
internal sealed partial class ChatCommands(BotService bots, ILogger<ChatCommands> logger) : IHostedService
{
	/// <summary>How many items <c>!queue</c> shows.</summary>
	private const int QueueShown = 10;

	public Task StartAsync(CancellationToken cancellationToken)
	{
		bots.ChatMessageReceived += OnMessage;
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken cancellationToken)
	{
		bots.ChatMessageReceived -= OnMessage;
		return Task.CompletedTask;
	}

	private void OnMessage(Guid bot, ChatMessage message)
	{
		if (Parse(message.Text) is not { Command: var name, Argument: var argument }
			|| bots.ChatRequester(bot, message.Sender) is not Result<Requester>.Ok(var requester))
			return;
		var command = new Command(bot, requester, ChatOrigin.Of(message));
		Task<Reply?>? handling = name switch
		{
			"play" => Play(command, argument),
			"queue" => Show(command, playback => new Reply(command.Origin.Private,
				new ChatNotice.Queue([.. playback.Queue.Take(QueueShown)], playback.Queue.Count))),
			"np" => Show(command, playback => new Reply(command.Origin.Answer, new ChatNotice.Current(playback.Player))),
			"help" => Task.FromResult<Reply?>(new Reply(command.Origin.Private, new ChatNotice.Help())),
			"pause" => Done(command, bots.Pause(bot, command.By), new ChatNotice.Paused()),
			"resume" => Done(command, bots.Play(bot, command.By), new ChatNotice.Resumed()),
			"skip" => Skip(command),
			"volume" => Volume(command, argument),
			"remove" => Remove(command, argument),
			"stop" => Done(command, bots.Stop(bot, command.By), new ChatNotice.Stopped()),
			_ => null,
		};
		if (handling is not null)
			_ = Run(bot, handling);
	}

	/// <summary>The bot confirms the item itself once it is resolved.</summary>
	private async Task<Reply?> Play(Command command, string query)
	{
		if (query.Length == 0)
			return bots.MayEnqueue(command.Bot, command.By) is { } refusal
				? command.Refused(refusal)
				: new Reply(command.Origin.Private, new ChatNotice.PlayUsage());
		return await bots.Enqueue(command.Bot, query, command.By, command.Origin) is Result<Guid>.Refused(var reason)
			? command.Refused(reason)
			: null;
	}

	/// <summary>Answers from what plays and what follows.</summary>
	private Task<Reply?> Show(Command command, Func<PlaybackView, Reply> answer) =>
		Task.FromResult<Reply?>(bots.Playback(command.Bot, command.By) switch
		{
			Result<PlaybackView>.Ok(var playback) => answer(playback),
			Result<PlaybackView>.Refused(var reason) => command.Refused(reason),
			_ => null,
		});

	/// <summary>Numbered as <c>!queue</c> shows the queue. What is no number is not found either.</summary>
	private Task<Reply?> Remove(Command command, string argument) =>
		Done(command, bots.RemoveAt(command.Bot, NumberOr(argument, 0), command.By), removed => new ChatNotice.Removed(removed));

	/// <summary>What is no number is refused like any volume outside the range, once the requester may set it.</summary>
	private Task<Reply?> Volume(Command command, string argument)
	{
		var volume = NumberOr(argument, -1);
		return Done(command, bots.SetVolume(command.Bot, volume, command.By), new ChatNotice.VolumeSet(volume));
	}

	private Task<Reply?> Skip(Command command) =>
		Done(command, bots.SkipCurrent(command.Bot, command.By), skipped => new ChatNotice.Skipped(skipped));

	/// <summary>Confirms a command where it came from.</summary>
	private static Task<Reply?> Done<T>(Command command, Task<Result<T>> running, ChatNotice confirmation) =>
		Done(command, running, _ => confirmation);

	/// <inheritdoc cref="Done{T}(Command, Task{Result{T}}, ChatNotice)"/>
	private static async Task<Reply?> Done<T>(Command command, Task<Result<T>> running, Func<T, ChatNotice> confirmation) =>
		await running switch
		{
			Result<T>.Ok(var value) => new Reply(command.Origin.Answer, confirmation(value)),
			Result<T>.Refused(var reason) => command.Refused(reason),
			_ => null,
		};

	/// <summary>A whole number of digits only, or the fallback.</summary>
	private static int NumberOr(string argument, int fallback) =>
		int.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : fallback;

	/// <summary>The name of the command in lower case and the rest of the message.</summary>
	private static (string Command, string Argument)? Parse(string text)
	{
		var trimmed = text.Trim();
		if (!trimmed.StartsWith('!'))
			return null;
		var end = trimmed.IndexOfAny([' ', '\t', '\n', '\r']);
		return end < 0
			? (trimmed[1..].ToLowerInvariant(), "")
			: (trimmed[1..end].ToLowerInvariant(), trimmed[end..].Trim());
	}

	private async Task Run(Guid bot, Task<Reply?> handling)
	{
		try
		{
			if (await handling is var (target, notice))
				bots.Answer(bot, target, notice);
		}
		catch (Exception e)
		{
			LogFailed(e);
		}
	}

	[LoggerMessage(LogLevel.Error, "A chat command failed")]
	private partial void LogFailed(Exception exception);

	/// <summary>One chat command to one bot.</summary>
	private sealed record Command(Guid Bot, Requester By, ChatOrigin Origin)
	{
		/// <summary>Refusals go to the requester alone.</summary>
		public Reply Refused(Refusal reason) => new(Origin.Private, new ChatNotice.Refused(reason));
	}

	private sealed record Reply(ChatTarget Target, ChatNotice Notice);
}
