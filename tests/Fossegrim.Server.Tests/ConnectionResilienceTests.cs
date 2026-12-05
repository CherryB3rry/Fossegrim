using Fossegrim.Contracts;
using Fossegrim.Core.Bots;
using BotConnection = Fossegrim.Contracts.BotConnection;
using BotState = Fossegrim.Contracts.BotState;
using ConnectionState = Fossegrim.Contracts.ConnectionState;

namespace Fossegrim.Server.Tests;

/// <summary>What the bot does when its connection fails or breaks.</summary>
public sealed class ConnectionResilienceTests : BotTest
{
	[Fact]
	public async Task LostConnectionIsTriedAgainAfterASecond()
	{
		var (server, bot) = await StartWithBot();
		await ConnectSuccessfully(server, bot);
		var connection = server.Voice.Connection;

		connection.Lose("The server stopped.");

		var waiting = await bot.Reaches(ConnectionState.Backoff);
		Assert.Equal("The server stopped.", waiting.Connection.Reason);
		await connection.Left();
		await NoAttemptAfter(bot, connection, TimeSpan.FromSeconds(1) - TimeSpan.FromMilliseconds(1));
		Clock.Advance(TimeSpan.FromMilliseconds(1));
		(await connection.NextAttempt()).Succeed();
		Assert.Null((await bot.Reaches(ConnectionState.Connected)).Connection.Reason);
	}

	[Theory]
	[InlineData(true, "The server cannot be reached.")]
	[InlineData(false, "Unexpected error (InvalidOperationException).")]
	public async Task FailedAttemptIsTriedAgain(bool expected, string reason)
	{
		var (server, bot) = await StartWithBot();
		using var connecting = await bot.Connect();

		(await server.Voice.Connection.NextAttempt()).Fail(expected
			? new VoiceConnectionException("The server cannot be reached.")
			: new InvalidOperationException("something internal"));

		Assert.Equal(reason, (await bot.Reaches(ConnectionState.Backoff)).Connection.Reason);
		Clock.Advance(TimeSpan.FromSeconds(1));
		(await server.Voice.Connection.NextAttempt()).Succeed();
		await bot.Reaches(ConnectionState.Connected);
	}

	[Fact]
	public async Task AttemptWithoutAnswerIsGivenUpAfter30Seconds()
	{
		var (server, bot) = await StartWithBot();
		using var connecting = await bot.Connect();
		var attempt = await server.Voice.Connection.NextAttempt();

		Clock.Advance(TimeSpan.FromSeconds(29));
		Assert.False(attempt.Result.IsCompleted);
		Clock.Advance(TimeSpan.FromSeconds(1));

		Assert.Equal("The server did not answer in time.", (await bot.Reaches(ConnectionState.Backoff)).Connection.Reason);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => attempt.Result);
	}

	[Fact]
	public async Task DelayDoublesUpToAMinute()
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;
		using var connecting = await bot.Connect();

		foreach (var seconds in new[] { 1, 2, 4, 8, 16, 32, 60, 60 })
		{
			(await connection.NextAttempt()).Fail(new VoiceConnectionException("The server cannot be reached."));
			await bot.Reaches(ConnectionState.Backoff);
			await NoAttemptAfter(bot, connection, TimeSpan.FromSeconds(seconds) - TimeSpan.FromMilliseconds(1));
			Clock.Advance(TimeSpan.FromMilliseconds(1));
		}
		(await connection.NextAttempt()).Succeed();
		await bot.Reaches(ConnectionState.Connected);
	}

	[Fact]
	public async Task DelayStartsAgainAfterAMinuteOfStableConnection()
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;
		await ConnectSuccessfully(server, bot);
		await LoseAndReconnectAfter(TimeSpan.FromSeconds(1));

		Clock.Advance(TimeSpan.FromSeconds(59));
		await LoseAndReconnectAfter(TimeSpan.FromSeconds(2));

		Clock.Advance(TimeSpan.FromSeconds(60));
		await LoseAndReconnectAfter(TimeSpan.FromSeconds(1));

		async Task LoseAndReconnectAfter(TimeSpan delay)
		{
			connection.Lose("The server does not answer.");
			await bot.Reaches(ConnectionState.Backoff);
			await NoAttemptAfter(bot, connection, delay - TimeSpan.FromMilliseconds(1));
			Clock.Advance(TimeSpan.FromMilliseconds(1));
			(await connection.NextAttempt()).Succeed();
			await bot.Reaches(ConnectionState.Connected);
		}
	}

	[Theory]
	[InlineData(ConnectionFailure.WrongServerPassword, "invalid server password")]
	[InlineData(ConnectionFailure.Banned, "connection failed, you are banned")]
	[InlineData(ConnectionFailure.SecurityLevelTooLow, "The server needs an identity of security level 20.")]
	[InlineData(ConnectionFailure.InvalidIdentity, "The identity of the bot is damaged.")]
	public async Task AttemptThatRetryingCannotFixFails(ConnectionFailure failure, string reason)
	{
		var (server, bot) = await StartWithBot();
		using var connecting = await bot.Connect();

		(await server.Voice.Connection.NextAttempt()).Fail(new VoiceConnectionException(reason, failure));

		Assert.Equal(new BotConnection(ConnectionState.Failed, reason), (await bot.Reaches(ConnectionState.Failed)).Connection);
		await NoAttemptAfter(bot, server.Voice.Connection, TimeSpan.FromMinutes(5));
	}

	[Theory]
	[InlineData(ConnectionFailure.KickedFromServer, "The bot was kicked from the server.")]
	[InlineData(ConnectionFailure.Banned, "The bot was banned from the server.")]
	public async Task KickOrBanFailsUntilSomeoneConnects(ConnectionFailure failure, string reason)
	{
		var (server, bot) = await StartWithBot();
		await ConnectSuccessfully(server, bot);

		server.Voice.Connection.Lose(reason, failure);

		Assert.Equal(reason, (await bot.Reaches(ConnectionState.Failed)).Connection.Reason);
		await NoAttemptAfter(bot, server.Voice.Connection, TimeSpan.FromMinutes(5));
		await ConnectSuccessfully(server, bot);
	}

	[Theory]
	[InlineData(ConnectionState.Connecting)]
	[InlineData(ConnectionState.Connected)]
	[InlineData(ConnectionState.Backoff)]
	[InlineData(ConnectionState.Failed)]
	public async Task DisconnectStopsTheBotInEveryState(ConnectionState from)
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;
		using var connecting = await bot.Connect();
		var attempt = await connection.NextAttempt();
		switch (from)
		{
		case ConnectionState.Connected:
			attempt.Succeed();
			break;
		case ConnectionState.Backoff:
			attempt.Fail(new VoiceConnectionException("The server cannot be reached."));
			break;
		case ConnectionState.Failed:
			attempt.Fail(new VoiceConnectionException("invalid server password", ConnectionFailure.WrongServerPassword));
			break;
		}
		await bot.Reaches(from);

		using var response = await bot.Disconnect();

		Assert.Equal(new BotConnection(ConnectionState.Stopped, null), (await response.Read<BotState>()).Connection);
		await NoAttemptAfter(bot, connection, TimeSpan.FromMinutes(5));
		Assert.False(connection.IsConnected);
		Assert.Equal(ConnectionState.Stopped, (await bot.State()).Connection.State);
	}

	[Fact]
	public async Task ConnectWhileWaitingKeepsTheDelay()
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;
		await ConnectSuccessfully(server, bot);
		connection.Lose("The server does not answer.");
		await bot.Reaches(ConnectionState.Backoff);

		using var response = await bot.Connect();

		Assert.Equal(ConnectionState.Backoff, (await response.Read<BotState>()).Connection.State);
		await NoAttemptAfter(bot, connection, TimeSpan.FromMilliseconds(999));
		Clock.Advance(TimeSpan.FromMilliseconds(1));
		(await connection.NextAttempt()).Succeed();
		await bot.Reaches(ConnectionState.Connected);
	}

	[Fact]
	public async Task ConnectAfterStopStartsWithTheShortestDelay()
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;
		using var connecting = await bot.Connect();
		(await connection.NextAttempt()).Fail(new VoiceConnectionException("The server cannot be reached."));
		await bot.Reaches(ConnectionState.Backoff);
		Clock.Advance(TimeSpan.FromSeconds(1));
		(await connection.NextAttempt()).Fail(new VoiceConnectionException("The server cannot be reached."));
		await bot.Reaches(ConnectionState.Backoff);
		using var stopped = await bot.Disconnect();

		using var again = await bot.Connect();
		(await connection.NextAttempt()).Fail(new VoiceConnectionException("The server cannot be reached."));
		await bot.Reaches(ConnectionState.Backoff);

		Clock.Advance(TimeSpan.FromSeconds(1));
		(await connection.NextAttempt()).Succeed();
		await bot.Reaches(ConnectionState.Connected);
	}

	[Fact]
	public async Task ChannelThatCannotBeJoinedIsReported()
	{
		var (server, bot) = await StartWithBot();
		using var connecting = await bot.Connect();

		(await server.Voice.Connection.NextAttempt()).Succeed(channelProblem: "The channel does not exist.");

		var connected = await bot.Reaches(ConnectionState.Connected);
		Assert.Equal(new BotConnection(ConnectionState.Connected, null, "The channel does not exist."), connected.Connection);

		server.Voice.Connection.Move("/7");
		await bot.Has(state => state.Connection.ChannelProblem is null);
	}

	[Fact]
	public async Task BotStaysInTheChannelItWasMovedTo()
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;
		await ConnectSuccessfully(server, bot);

		connection.Move("/7");

		await NoAttemptAfter(bot, connection, TimeSpan.FromMinutes(5));
		Assert.Equal(new BotConnection(ConnectionState.Connected, null), (await bot.State()).Connection);
		Assert.True(connection.IsConnected);

		connection.Lose("The server does not answer.");
		await bot.Reaches(ConnectionState.Backoff);
		Clock.Advance(TimeSpan.FromSeconds(1));
		var attempt = await connection.NextAttempt();
		Assert.Equal("/7", attempt.Settings.LastChannel);
		Assert.Equal("Lobby/Music", attempt.Settings.Channel);
	}

	[Fact]
	public async Task ConnectInTheAppGoesToTheConfiguredChannel()
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;
		await ConnectSuccessfully(server, bot);
		connection.Move("/7");
		connection.Lose("The bot was kicked from the server.", ConnectionFailure.KickedFromServer);
		await bot.Reaches(ConnectionState.Failed);

		using var connecting = await bot.Connect();

		Assert.Null((await connection.NextAttempt()).Settings.LastChannel);
	}

	[Fact]
	public async Task ChangedChannelReplacesTheOneTheBotWasMovedTo()
	{
		var (server, bot) = await StartWithBot();
		var connection = server.Voice.Connection;
		await ConnectSuccessfully(server, bot);
		connection.Move("/7");

		using var changed = await bot.Put("settings", new { serverAddress = "ts.example.net:9988", nickname = "Music", channel = "Radio" });
		changed.EnsureSuccessStatusCode();
		connection.Lose("The server does not answer.");
		await bot.Reaches(ConnectionState.Backoff);
		Clock.Advance(TimeSpan.FromSeconds(1));

		var attempt = await connection.NextAttempt();
		Assert.Null(attempt.Settings.LastChannel);
		Assert.Equal("Radio", attempt.Settings.Channel);
	}

	[Fact]
	public async Task ConnectedBotConnectsAgainAfterARestartOfTheServer()
	{
		var (first, bot) = await StartWithBot();
		await ConnectSuccessfully(first, bot);
		first.Voice.Connection.Move("/7");
		await first.DisposeAsync();

		var second = StartServer();

		var attempt = await second.Voice.Connection.NextAttempt();
		Assert.Equal("/7", attempt.Settings.LastChannel);
		attempt.Succeed();
		await bot.On(second).Reaches(ConnectionState.Connected);
	}

	[Fact]
	public async Task WaitingBotConnectsAgainAfterARestartOfTheServer()
	{
		var (first, bot) = await StartWithBot();
		using var connecting = await bot.Connect();
		(await first.Voice.Connection.NextAttempt()).Fail(new VoiceConnectionException("The server cannot be reached."));
		await bot.Reaches(ConnectionState.Backoff);
		await first.DisposeAsync();

		var second = StartServer();

		(await second.Voice.Connection.NextAttempt()).Succeed();
		await bot.On(second).Reaches(ConnectionState.Connected);
	}

	[Fact]
	public async Task ConnectedBotThatShouldNotConnectOnStartWaitsAfterARestartOfTheServer()
	{
		var (first, bot) = await StartWithBot();
		using (var changed = await bot.Put("settings", new { serverAddress = "ts.example.net:9988", nickname = "Music", connectOnStart = false }))
			changed.EnsureSuccessStatusCode();
		await ConnectSuccessfully(first, bot);
		await first.DisposeAsync();

		var second = StartServer();

		Assert.Equal(ConnectionState.Stopped, (await bot.On(second).State()).Connection.State);
		await NoAttemptAfter(bot.On(second), second.Voice.Connection, TimeSpan.FromMinutes(5));
		// It was not connected when this server stopped, so not after the next start either, once it should again.
		using (var changed = await bot.On(second).Put("settings", new { serverAddress = "ts.example.net:9988", nickname = "Music", connectOnStart = true }))
			changed.EnsureSuccessStatusCode();
		await second.DisposeAsync();
		var third = StartServer();
		await NoAttemptAfter(bot.On(third), third.Voice.Connection, TimeSpan.FromMinutes(5));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task StoppedOrFailedBotStaysStoppedAfterARestartOfTheServer(bool kicked)
	{
		var (first, bot) = await StartWithBot();
		await ConnectSuccessfully(first, bot);
		if (kicked)
		{
			first.Voice.Connection.Lose("The bot was kicked from the server.", ConnectionFailure.KickedFromServer);
			await bot.Reaches(ConnectionState.Failed);
		}
		else
		{
			using var stopped = await bot.Disconnect();
		}
		await first.DisposeAsync();

		var second = StartServer();

		Assert.Equal(ConnectionState.Stopped, (await bot.On(second).State()).Connection.State);
		await NoAttemptAfter(bot.On(second), second.Voice.Connection, TimeSpan.FromMinutes(5));
	}

	/// <summary>Moves the clock and checks that the bot did not start another attempt meanwhile.</summary>
	private async Task NoAttemptAfter(BotClient bot, FakeVoiceConnection connection, TimeSpan time)
	{
		Clock.Advance(time);
		// The clock has told the bot what is due before it returns. The bot answers a change of its settings only once it
		// has handled what came before; an attempt it started then shows in its state.
		using var unchanged = await bot.Put("settings", Settings);
		unchanged.EnsureSuccessStatusCode();
		Assert.NotEqual(ConnectionState.Connecting, (await bot.State()).Connection.State);
		Assert.False(connection.HasNextAttempt);
	}
}
