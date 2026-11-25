using System.Net;
using Fossegrim.Contracts;
using Fossegrim.Core.Bots;
using BotConnection = Fossegrim.Contracts.BotConnection;
using BotState = Fossegrim.Contracts.BotState;
using ConnectionState = Fossegrim.Contracts.ConnectionState;

namespace Fossegrim.Server.Tests;

public sealed class BotConnectionTests : ServerTest
{
	private static readonly object Settings = new
	{
		serverAddress = "ts.example.net:9988",
		nickname = "Music",
		channel = "Lobby/Music",
		serverPassword = "server-pw",
		channelPassword = "channel-pw",
	};

	[Fact]
	public async Task ConnectTakesTheBotToItsChannel()
	{
		var (server, bot) = await StartWithBot();

		using var response = await bot.Connect();

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Equal(ConnectionState.Connecting, (await response.Read<BotState>()).Connection.State);
		var attempt = await server.Voice.Connection.NextAttempt();
		Assert.Equal("ts.example.net:9988", attempt.Settings.ServerAddress);
		Assert.Equal("Music", attempt.Settings.Nickname);
		Assert.Equal("Lobby/Music", attempt.Settings.Channel);
		Assert.Equal("server-pw", attempt.Settings.ServerPassword?.Reveal());
		Assert.Equal("channel-pw", attempt.Settings.ChannelPassword?.Reveal());
		Assert.Equal(ConnectionState.Connecting, (await bot.State()).Connection.State);

		attempt.Succeed();

		var connected = await bot.Reaches(ConnectionState.Connected);
		Assert.Null(connected.Connection.Reason);
	}

	[Fact]
	public async Task DisconnectTakesTheBotOffTheServer()
	{
		var (server, bot) = await StartWithBot();
		await ConnectSuccessfully(server, bot);

		using var response = await bot.Disconnect();

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
		Assert.Equal(ConnectionState.Stopped, (await response.Read<BotState>()).Connection.State);
		await server.Voice.Connection.Left();
		Assert.Equal(ConnectionState.Stopped, (await bot.State()).Connection.State);
	}

	[Fact]
	public async Task BotCanConnectAgain()
	{
		var (server, bot) = await StartWithBot();
		await ConnectSuccessfully(server, bot);
		using var disconnected = await bot.Disconnect();

		await ConnectSuccessfully(server, bot);

		Assert.True(server.Voice.Connection.IsConnected);
	}

	[Fact]
	public async Task EveryChangeOfTheStateRaisesItsVersion()
	{
		var (server, bot) = await StartWithBot();
		var versions = new List<long> { (await bot.State()).Version };

		using var connecting = await bot.Connect();
		versions.Add((await connecting.Read<BotState>()).Version);
		(await server.Voice.Connection.NextAttempt()).Succeed();
		versions.Add((await bot.Reaches(ConnectionState.Connected)).Version);
		using var stopped = await bot.Disconnect();
		versions.Add((await stopped.Read<BotState>()).Version);
		using var stoppedAgain = await bot.Disconnect();

		Assert.Equal(versions.Order().Distinct(), versions);
		Assert.Equal(versions[^1], (await stoppedAgain.Read<BotState>()).Version);
	}

	[Fact]
	public async Task ConnectingTwiceIsOneAttempt()
	{
		var (server, bot) = await StartWithBot();
		using var first = await bot.Connect();
		using var second = await bot.Connect();

		Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
		(await server.Voice.Connection.NextAttempt()).Succeed();
		await bot.Reaches(ConnectionState.Connected);
		using var third = await bot.Connect();
		Assert.Equal(ConnectionState.Connected, (await third.Read<BotState>()).Connection.State);
		Assert.False(server.Voice.Connection.HasNextAttempt);
	}

	[Fact]
	public async Task DisconnectWhileConnectingCancelsTheAttempt()
	{
		var (server, bot) = await StartWithBot();
		using var connecting = await bot.Connect();
		var attempt = await server.Voice.Connection.NextAttempt();

		using var response = await bot.Disconnect();

		Assert.Equal(ConnectionState.Stopped, (await response.Read<BotState>()).Connection.State);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => attempt.Result);
		await server.Voice.Connection.Left();
		Assert.Equal(ConnectionState.Stopped, (await bot.State()).Connection.State);
	}

	[Fact]
	public async Task NewAttemptWaitsUntilTheOldConnectionIsClosed()
	{
		var (server, bot) = await StartWithBot();
		await ConnectSuccessfully(server, bot);
		var connection = server.Voice.Connection;
		connection.HoldDisconnect = new TaskCompletionSource();

		using var disconnected = await bot.Disconnect();
		using var connecting = await bot.Connect();
		await connection.DisconnectHeld;
		Assert.Equal(ConnectionState.Connecting, (await connecting.Read<BotState>()).Connection.State);
		Assert.False(connection.HasNextAttempt);

		// What is still reported about the old connection is not about the new attempt.
		connection.Lose("The old connection broke.");
		connection.HoldDisconnect.SetResult();
		connection.HoldDisconnect = null;
		(await connection.NextAttempt()).Succeed();

		await bot.Reaches(ConnectionState.Connected);
	}

	[Fact]
	public async Task OldConnectionThatDoesNotCloseIsGivenUp()
	{
		var (server, bot) = await StartWithBot();
		await ConnectSuccessfully(server, bot);
		var connection = server.Voice.Connection;
		connection.HoldDisconnect = new TaskCompletionSource();
		using var disconnected = await bot.Disconnect();
		using var connecting = await bot.Connect();
		await connection.DisconnectHeld;

		Clock.Advance(TimeSpan.FromSeconds(5));

		(await connection.NextAttempt()).Succeed();
		await bot.Reaches(ConnectionState.Connected);
		connection.HoldDisconnect = null;
	}

	[Theory]
	[InlineData(true, "invalid server password")]
	[InlineData(false, "Unexpected error (InvalidOperationException).")]
	public async Task FailedAttemptShowsTheReason(bool expected, string reason)
	{
		var (server, bot) = await StartWithBot();
		using var connecting = await bot.Connect();

		(await server.Voice.Connection.NextAttempt()).Fail(expected
			? new VoiceConnectionException("invalid server password")
			: new InvalidOperationException("something internal"));

		Assert.Equal(reason, (await bot.Reaches(ConnectionState.Failed)).Connection.Reason);
		await ConnectSuccessfully(server, bot);
	}

	[Fact]
	public async Task AttemptWithoutAnswerFailsAfterATime()
	{
		var (server, bot) = await StartWithBot();
		using var connecting = await bot.Connect();
		var attempt = await server.Voice.Connection.NextAttempt();

		Clock.Advance(TimeSpan.FromSeconds(29));
		Assert.False(attempt.Result.IsCompleted);
		Clock.Advance(TimeSpan.FromSeconds(1));

		Assert.NotNull((await bot.Reaches(ConnectionState.Failed)).Connection.Reason);
		await ConnectSuccessfully(server, bot);
	}

	[Fact]
	public async Task LostConnectionShowsTheReason()
	{
		var (server, bot) = await StartWithBot();
		await ConnectSuccessfully(server, bot);

		server.Voice.Connection.Lose("The server stopped.");

		Assert.Equal("The server stopped.", (await bot.Reaches(ConnectionState.Failed)).Connection.Reason);
		using var disconnected = await bot.Disconnect();
		Assert.Equal(new BotConnection(ConnectionState.Stopped, null), (await disconnected.Read<BotState>()).Connection);
	}

	[Fact]
	public async Task OneBotDoesNotAffectAnother()
	{
		var server = StartServer();
		using var owner = await server.PairOwner();
		var first = await BotClient.Create(owner, Settings);
		var second = await BotClient.Create(owner, Settings);

		using var connecting = await second.Connect();

		Assert.Equal(ConnectionState.Connecting, (await second.State()).Connection.State);
		Assert.Equal(ConnectionState.Stopped, (await first.State()).Connection.State);
	}

	[Fact]
	public async Task OperatorMayConnectAndDisconnect()
	{
		var (server, bot) = await StartWithBot();
		using var client = await PairOperator(server);
		var asOperator = bot.As(client);

		await ConnectSuccessfully(server, asOperator);
		using var response = await asOperator.Disconnect();

		Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
	}

	[Theory]
	[InlineData("connect")]
	[InlineData("disconnect")]
	public async Task UnknownBotAnswers404(string action)
	{
		var server = StartServer();
		using var owner = await server.PairOwner();

		using var response = await owner.Post($"/api/v1/bots/{Guid.NewGuid()}/{action}");

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	public async Task StoppingTheServerTakesTheBotOffTheServer()
	{
		var (server, bot) = await StartWithBot();
		await ConnectSuccessfully(server, bot);

		await server.DisposeAsync();

		Assert.False(server.Voice.Connection.IsConnected);
	}

	private static async Task ConnectSuccessfully(InMemoryServer server, BotClient bot)
	{
		using var response = await bot.Connect();
		response.EnsureSuccessStatusCode();
		(await server.Voice.Connection.NextAttempt()).Succeed();
		await bot.Reaches(ConnectionState.Connected);
	}

	private async Task<(InMemoryServer Server, BotClient Bot)> StartWithBot()
	{
		var server = StartServer();
		return (server, await BotClient.Create(await server.PairOwner(), Settings));
	}
}
