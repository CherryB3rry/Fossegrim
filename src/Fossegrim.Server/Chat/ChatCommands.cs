using Fossegrim.Core;
using Fossegrim.Core.Bots;

namespace Fossegrim.Server.Chat;

/// <summary>
/// The chat commands of TeamSpeak users: turns each into the same use case as the API. The bot answers by itself.
/// Anything that is not a known command is ignored.
/// </summary>
internal sealed partial class ChatCommands(BotService bots, ILogger<ChatCommands> logger) : IHostedService
{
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
		if (Parse(message.Text) is not { Command: var command, Argument: var argument })
			return;
		switch (command)
		{
		case "play":
			_ = Run(bots.Enqueue(bot, argument, RequesterOf(message.Sender), ChatOrigin.Of(message)));
			break;
		}
	}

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

	/// <summary>Until the owner can choose who controls the bot in chat, every TeamSpeak user is a DJ.</summary>
	private static Requester RequesterOf(ChatSender sender) => new(sender.UniqueId, sender.Nickname, RequesterRole.DJ);

	private async Task Run<T>(Task<Result<T>> command)
	{
		try
		{
			await command;
		}
		catch (Exception e)
		{
			LogFailed(e);
		}
	}

	[LoggerMessage(LogLevel.Error, "A chat command failed")]
	private partial void LogFailed(Exception exception);
}
