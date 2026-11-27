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

	[Fact]
	public async Task TwoSkipsAtOnceSkipOneTrack()
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;
		await Playing(server, bot);
		await Queued(server, bot, Next, "Never Gonna Give You Up");
		var third = await Queued(server, bot, Third, "Gangnam Style");
		var bob = new ChatSender("8", "bob-unique-id=", "Bob");
		// Both arrive while the bot is busy with something else.
		using var hold = server.BotEvents.Hold = new ManualResetEventSlim();
		var busy = bot.Player("pause");
		await server.BotEvents.Held;

		connection.Say("!skip");
		connection.Say("!skip", bob);
		hold.Set();
		(await busy).Dispose();

		Assert.Equal(
			[new SentChat(Channel, "Skipped: Me at the zoo."), new SentChat(new ChatTarget.User("8"), "That track is not playing any more.")],
			(await Task.WhenAll(connection.NextChat(), connection.NextChat())).OrderBy(chat => chat.Text));
		var state = await bot.State();
		Assert.Equal("Never Gonna Give You Up", state.Player.Current?.Title);
		Assert.Equal([third], state.Queue.Select(item => item.Id));
	}

	[Fact]
	public async Task SkipWhenNothingPlaysIsAnsweredPrivately()
	{
		var (server, _) = await StartWithBot();
		var connection = server.Voice.Connection;

		connection.Say("!skip");

		Assert.Equal(new SentChat(Alice, "Nothing is playing."), await connection.NextChat());
	}

	[Fact]
	public async Task StopIsConfirmedWhereItCameFrom()
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;
		await Playing(server, bot);

		connection.Say("!stop", isPrivate: true);

		Assert.Equal(new SentChat(Alice, "Stopped."), await connection.NextChat());
		await bot.Plays(PlayerState.Idle);
	}
}
