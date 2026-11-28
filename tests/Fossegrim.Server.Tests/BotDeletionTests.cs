using System.Net;
using Fossegrim.Contracts;
using Microsoft.Data.Sqlite;

namespace Fossegrim.Server.Tests;

/// <summary>An Owner deletes a bot: it leaves TeamSpeak, stops, and nothing of it is kept.</summary>
public sealed class BotDeletionTests : PlayerTest
{
	[Fact]
	public async Task DeletedBotIsNoLongerListed()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var bot = await BotClient.Create(server, owner, Settings);
		var kept = await BotClient.Create(server, owner, Settings);

		using var response = await bot.Delete();

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Equal([kept.Id], (await owner.Get<BotSummary[]>("/api/v1/bots")).Select(listed => listed.Id));
	}

	[Fact]
	public async Task ConnectedBotLeavesTeamSpeakBeforeTheAnswer()
	{
		var (server, bot) = await StartWithBot();
		await ConnectSuccessfully(server, bot);
		var connection = server.Voice.Connection;
		var leave = new TaskCompletionSource();
		connection.HoldDisconnect = leave;

		var deleting = bot.Delete();
		await connection.DisconnectHeld;

		Assert.False(deleting.IsCompleted);
		leave.SetResult();
		using var response = await deleting;
		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.False(connection.IsConnected);
	}

	[Fact]
	public async Task BotThatIsConnectingGivesUpItsAttempt()
	{
		var (server, bot) = await StartWithBot();
		using (await bot.Connect())
		{
		}
		var attempt = await server.Voice.Connection.NextAttempt();

		using var response = await bot.Delete();

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		await GivenUp(attempt);
		Assert.False(server.Voice.Connection.IsConnected);
	}

	[Fact]
	public async Task RetryThatIsDueDoesNotBringTheBotBack()
	{
		var (server, bot) = await StartWithBot();
		await ConnectSuccessfully(server, bot);
		var connection = server.Voice.Connection;
		connection.Lose("The server stopped.");
		await bot.Reaches(ConnectionState.Backoff);
		await connection.Left();

		using var response = await bot.Delete();
		Clock.Advance(TimeSpan.FromMinutes(1));

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.False(connection.HasNextAttempt);
		Assert.False(connection.IsConnected);
	}

	[Fact]
	public async Task FailedBotIsDeleted()
	{
		var (server, bot) = await StartWithBot();
		await ConnectSuccessfully(server, bot);
		server.Voice.Connection.Lose("The identity was refused.", Core.Bots.ConnectionFailure.InvalidIdentity);
		await bot.Reaches(ConnectionState.Failed);

		using var response = await bot.Delete();

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		await bot.Gone();
	}

	[Fact]
	public async Task CrashedBotDoesNotComeBack()
	{
		var (server, bot) = await StartWithBot();
		await ConnectSuccessfully(server, bot);
		var connection = server.Voice.Connection;
		// The bot starts again after the crash and waits there, before it tries to connect again.
		var hold = new ManualResetEventSlim(false);
		server.BotEvents.Hold = hold;
		connection.Crash();
		await server.BotEvents.Held;

		var deleting = bot.Delete();
		await bot.Gone();
		hold.Set();

		using var response = await deleting;
		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		while (connection.HasNextAttempt)
			await GivenUp(await connection.NextAttempt());
		Assert.False(connection.IsConnected);
	}

	[Fact]
	public async Task WhatPlaysIsDisposed()
	{
		var (server, bot) = await StartWithBot();
		await Playing(server, bot);
		var source = await server.Media.NextOpened();

		using var response = await bot.Delete();

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.True(source.IsDisposed);
		Assert.Null(server.Voice.Connection.FakeAudio.Current);
	}

	[Fact]
	public async Task StreamOfATrackThatIsStartingIsGivenUp()
	{
		var (server, bot) = await StartWithBot();
		server.Media.Add(Zoo, "Me at the zoo");
		var held = server.Media.HoldStream(Zoo);
		await ConnectSuccessfully(server, bot);
		using (await bot.Enqueue(Zoo))
			await held.Asked;

		using var response = await bot.Delete();

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		await held.GivenUp;
	}

	[Fact]
	public async Task NothingOfTheBotIsKept()
	{
		var first = StartServer();
		var (owner, token) = await PairOwnerWithToken(first);
		var bot = await BotClient.Create(first, owner, Settings);
		await bot.SetRoles("nobody", djGroups: ["7"], djUsers: [FakeVoiceConnection.Alice.UniqueId]);
		await Playing(first, bot);
		await Queued(first, bot, Next, "Never Gonna Give You Up");
		Assert.NotEmpty(await bot.History());
		var kept = await BotClient.Create(first, owner, Settings);
		Assert.NotEmpty(SecretFilesOf(bot.Id));

		using (var response = await bot.Delete())
			Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		first.Dispose();
		var later = StartServer();
		using var client = later.CreateClientWithToken(token);

		Assert.Equal([kept.Id], (await client.Get<BotSummary[]>("/api/v1/bots")).Select(listed => listed.Id));
		Assert.Single(later.Voice.Connections);
		Assert.Empty(SecretFilesOf(bot.Id));
		Assert.NotEmpty(SecretFilesOf(kept.Id));
		using var database = new SqliteConnection($"Data Source={Path.Combine(DataDirectory, "fossegrim.db")};Pooling=False");
		database.Open();
		foreach (var (table, column) in new[]
			{ ("bots", "id"), ("queue_items", "bot_id"), ("history", "bot_id"), ("dj_groups", "bot_id"), ("dj_users", "bot_id") })
		{
			using var command = database.CreateCommand();
			command.CommandText = $"SELECT count(*) FROM {table} WHERE {column} = $id";
			command.Parameters.AddWithValue("$id", bot.Id.ToString());
			Assert.Equal(0L, (long)command.ExecuteScalar()!);
		}
	}

	private IEnumerable<string> SecretFilesOf(Guid bot) =>
		Directory.EnumerateFiles(Path.Combine(DataDirectory, "secrets"))
			.Where(file => Path.GetFileName(file).Contains(bot.ToString(), StringComparison.Ordinal));

	/// <summary>Completes when the bot has given up the attempt to connect.</summary>
	private static Task GivenUp(FakeConnectAttempt attempt) =>
		Assert.ThrowsAnyAsync<OperationCanceledException>(() => attempt.Result.WaitAsync(TimeSpan.FromSeconds(10)));
}
