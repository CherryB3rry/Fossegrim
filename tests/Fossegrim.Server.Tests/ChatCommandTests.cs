using Fossegrim.Core.Bots;
using PlayerState = Fossegrim.Contracts.PlayerState;

namespace Fossegrim.Server.Tests;

/// <summary>The chat commands of TeamSpeak users, and what the bot answers where.</summary>
public sealed class ChatCommandTests : PlayerTest
{
	private static readonly ChatTarget Channel = ChatTarget.Channel.Instance;
	private static readonly ChatTarget Alice = new ChatTarget.User("7");

	[Fact]
	public async Task PauseAndResumeAreConfirmedWhereTheyCameFrom()
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;
		await Playing(server, bot);

		connection.Say("!pause");

		Assert.Equal(new SentChat(Channel, "Paused."), await connection.NextChat());
		await bot.Plays(PlayerState.Paused);
		Assert.True(connection.FakeAudio.Paused);

		connection.Say("!resume", isPrivate: true);

		Assert.Equal(new SentChat(Alice, "Resumed."), await connection.NextChat());
		await bot.Plays(PlayerState.Playing);
		Assert.False(connection.FakeAudio.Paused);
	}
}
