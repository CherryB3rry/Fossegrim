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
		var bob = new ChatSender("8", "bob-unique-id=", "Bob") { InChannelOfBot = true };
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

	[Theory]
	[InlineData("!play")]
	[InlineData("!play   ")]
	public async Task PlayWithoutAnythingToPlayExplainsItselfPrivately(string message)
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;

		connection.Say(message);

		Assert.Equal(new SentChat(Alice, "Usage: !play <YouTube link or search>"), await connection.NextChat());
		Assert.Empty(await bot.Queue());
		Assert.Empty(server.Media.Resolved);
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

	[Fact]
	public async Task VolumeIsConfirmedWhereItCameFrom()
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;

		connection.Say("!volume 40");

		Assert.Equal(new SentChat(Channel, "Volume: 40."), await connection.NextChat());
		Assert.Equal(40, (await bot.State()).Player.Volume);
		Assert.Equal(40, connection.FakeAudio.Volume);
	}

	[Theory]
	[InlineData("!volume")]
	[InlineData("!volume loud")]
	[InlineData("!volume 101")]
	[InlineData("!volume -5")]
	[InlineData("!volume 4.5")]
	public async Task VolumeOutsideOfZeroTo100IsAnsweredPrivately(string message)
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;

		connection.Say(message);

		Assert.Equal(new SentChat(Alice, "The volume goes from 0 to 100."), await connection.NextChat());
		Assert.Equal(50, (await bot.State()).Player.Volume);
	}

	[Fact]
	public async Task RemoveTakesTheNumberOfTheQueue()
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;
		await Playing(server, bot);
		var second = await Queued(server, bot, Next, "Never Gonna Give You Up");
		await Queued(server, bot, Third, "Gangnam Style");

		connection.Say("!remove 2");

		Assert.Equal(new SentChat(Channel, "Removed: Gangnam Style."), await connection.NextChat());
		var state = await bot.State();
		Assert.Equal("Me at the zoo", state.Player.Current?.Title);
		Assert.Equal([second], state.Queue.Select(item => item.Id));
	}

	[Theory]
	[InlineData("!remove")]
	[InlineData("!remove 0")]
	[InlineData("!remove 2")]
	[InlineData("!remove first")]
	public async Task RemoveOfANumberThatIsNotQueuedIsAnsweredPrivately(string message)
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;
		await Queued(server, bot, Zoo, "Me at the zoo");

		connection.Say(message);

		Assert.Equal(new SentChat(Alice, "There is no such item in the queue. !queue shows the numbers."), await connection.NextChat());
		Assert.Single(await bot.Queue());
	}

	[Fact]
	public async Task QueueShowsTheNextTenItemsPrivately()
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;
		for (var i = 1; i <= 12; i++)
			await Queued(server, bot, $"https://youtu.be/track{i:00}", $"Track {i}");

		connection.Say("!queue");

		var answer = await connection.NextChat();
		Assert.Equal(Alice, answer.Target);
		Assert.Equal(
			string.Join('\n', [
				"Queue (12):",
				.. Enumerable.Range(1, 10).Select(i => $"{i}. Track {i} (3:\u206033), requested by Test PC"),
				"… and 2 more.",
			]),
			answer.Text);
	}

	[Fact]
	public async Task QueueOfLongTitlesFitsIntoOneMessage()
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;
		for (var i = 1; i <= 10; i++)
			await Queued(server, bot, $"https://youtu.be/track{i:00}", $"Track {i} " + new string('x', 200));

		connection.Say("!queue");

		var text = (await connection.NextChat()).Text;
		Assert.InRange(text.Length, 900, 1024);
		Assert.All(Enumerable.Range(1, 10), i => Assert.Contains($"\n{i}. Track {i} x", text));
	}

	[Fact]
	public async Task EmptyQueueIsSaidPrivately()
	{
		var (server, _) = await StartWithBot();
		var connection = server.Voice.Connection;

		connection.Say("!queue");

		Assert.Equal(new SentChat(Alice, "The queue is empty."), await connection.NextChat());
	}

	[Fact]
	public async Task NowPlayingIsAnsweredWhereItWasAsked()
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;
		await Playing(server, bot);

		connection.Say("!np");
		connection.Say("!NP", isPrivate: true);

		const string Text = $"Now playing: Me at the zoo (0:\u206019), requested by Test PC: {Zoo}";
		Assert.Equal(new SentChat(Channel, Text), await connection.NextChat());
		Assert.Equal(new SentChat(Alice, Text), await connection.NextChat());
	}

	[Fact]
	public async Task NowPlayingTellsWhenNothingPlays()
	{
		var (server, _) = await StartWithBot();
		var connection = server.Voice.Connection;

		connection.Say("!np");

		Assert.Equal(new SentChat(Channel, "Nothing is playing."), await connection.NextChat());
	}

	[Fact]
	public async Task HelpListsTheCommandsPrivately()
	{
		var (server, _) = await StartWithBot();
		var connection = server.Voice.Connection;

		connection.Say("!help");

		var answer = await connection.NextChat();
		Assert.Equal(Alice, answer.Target);
		Assert.All(
			["!play", "!queue", "!np", "!skip", "!remove", "!pause", "!resume", "!stop", "!volume", "!help"],
			command => Assert.Contains(command, answer.Text));
		Assert.InRange(answer.Text.Length, 1, 1024);
	}

	[Fact]
	public async Task OwnerCanTurnTheNowPlayingMessageOff()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var bot = await BotClient.Create(server, owner, Settings);
		var connection = server.Voice.Connection;
		(await owner.Put("/api/v1/server/settings", new { nowPlayingMessage = new { enabled = false } })).EnsureSuccessStatusCode();
		server.Media.Add(Zoo, "Me at the zoo");
		await ConnectSuccessfully(server, bot);

		using var response = await bot.Enqueue(Zoo);
		await connection.FakeAudio.NextPlayed();
		connection.FakeAudio.Start();

		// The description is set after the message would have been sent.
		Assert.Equal("Me at the zoo", await connection.NextDescription());
		Assert.Empty(connection.SentChats);
	}
}
