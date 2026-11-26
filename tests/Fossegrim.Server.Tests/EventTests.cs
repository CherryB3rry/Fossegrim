using System.Net;
using System.Text.Json;
using Fossegrim.Contracts;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;

namespace Fossegrim.Server.Tests;

/// <summary>What clients are told without asking.</summary>
public sealed class EventTests : ServerTest
{
	private static readonly object Settings = new { serverAddress = "ts.example.net", nickname = "Music" };

	// A throwaway test identity that no bot uses, as TS3AudioBot stores it.
	private const string Identity = "MCoDAgbAAgEgAiEA/nlJni5tVdlScGN7aNXC5c5W8wqv4dNYvyJWYa9H1qo=";
	private const ulong KeyOffset = 254;

	[Theory]
	[InlineData(HttpTransportType.WebSockets)]
	[InlineData(HttpTransportType.ServerSentEvents)]
	[InlineData(HttpTransportType.LongPolling)]
	public async Task MemberOfABotHearsEveryChangeOfItsConnection(HttpTransportType transport)
	{
		var server = StartServer();
		var (owner, token) = await PairOwnerWithToken(server);
		var bot = await BotClient.Create(server, owner, Settings);
		await using var events = await EventClient.Connect(server, token, transport);
		await events.Join(bot.Id);

		using var connecting = await bot.Connect();
		Assert.Equal(ConnectionState.Connecting, (await events.Next<BotStateChanged>()).Connection.State);
		(await server.Voice.Connection.NextAttempt()).Succeed();
		Assert.Equal(ConnectionState.Connected, (await events.Next<BotStateChanged>()).Connection.State);
		server.Voice.Connection.Lose("The server stopped.");
		Assert.Equal(
			new BotConnection(ConnectionState.Backoff, "The server stopped."),
			(await events.Next<BotStateChanged>()).Connection);
		using var stopped = await bot.Disconnect();
		var last = await events.Next<BotStateChanged>();

		Assert.Equal(new BotStateChanged(bot.Id, (await bot.State()).Version, "Music",
			new BotConnection(ConnectionState.Stopped, null)), last);
	}

	[Fact]
	public async Task OnlyJoinedBotsAreHeard()
	{
		var server = StartServer();
		var (owner, token) = await PairOwnerWithToken(server);
		var first = await BotClient.Create(server, owner, Settings);
		var second = await BotClient.Create(server, owner, Settings);
		await using var events = await EventClient.Connect(server, token);
		await events.Join(first.Id);

		using var other = await second.Connect();
		using var joined = await first.Connect();

		Assert.Equal(first.Id, (await events.Next<BotStateChanged>()).BotId);
	}

	[Fact]
	public async Task LeftBotIsNoLongerHeard()
	{
		var server = StartServer();
		var (owner, token) = await PairOwnerWithToken(server);
		var first = await BotClient.Create(server, owner, Settings);
		var second = await BotClient.Create(server, owner, Settings);
		await using var events = await EventClient.Connect(server, token);
		await events.Join(first.Id);
		await events.Join(second.Id);

		await events.Leave(first.Id);
		using var left = await first.Connect();
		using var stillJoined = await second.Connect();

		Assert.Equal(second.Id, (await events.Next<BotStateChanged>()).BotId);
	}

	[Fact]
	public async Task EveryConnectionIsTold()
	{
		var server = StartServer();
		var (owner, ownerToken) = await PairOwnerWithToken(server);
		var (_, operatorToken) = await PairOperatorWithToken(server);
		var bot = await BotClient.Create(server, owner, Settings);
		await using var first = await EventClient.Connect(server, ownerToken);
		await using var second = await EventClient.Connect(server, ownerToken);
		await using var asOperator = await EventClient.Connect(server, operatorToken);
		foreach (var client in new[] { first, second, asOperator })
			await client.Join(bot.Id);

		using var connecting = await bot.Connect();

		foreach (var client in new[] { first, second, asOperator })
			Assert.Equal(ConnectionState.Connecting, (await client.Next<BotStateChanged>()).Connection.State);
	}

	[Fact]
	public async Task OwnersHearOfChangedSettings()
	{
		var server = StartServer();
		var (owner, token) = await PairOwnerWithToken(server);
		var bot = await BotClient.Create(server, owner, Settings);
		await using var events = await EventClient.Connect(server, token);
		await events.Join(bot.Id);

		using var changed = await bot.Put("settings",
			new { serverAddress = "ts.example.org", nickname = "Music", channel = "Lobby", serverPassword = "server-pw" });
		var change = await events.Next<BotSettingsChanged>();

		Assert.Equal(
			new BotSettings("ts.example.org", "Music", "Lobby", SecretState.Set, SecretState.NotSet, SecretState.Set),
			change.Settings);
		Assert.Equal(bot.Id, change.BotId);
		Assert.True(change.Version > 1);
		Assert.Equal(change.Version, (await bot.State()).Version);
	}

	[Fact]
	public async Task ImportedIdentityChangesTheSettings()
	{
		var server = StartServer();
		var (owner, token) = await PairOwnerWithToken(server);
		var bot = await BotClient.Create(server, owner, Settings);
		await using var events = await EventClient.Connect(server, token);
		await events.Join(bot.Id);
		var before = (await bot.State()).Version;

		using var imported = await bot.Put("identity", new { identity = Identity, keyOffset = KeyOffset });

		Assert.True((await events.Next<BotSettingsChanged>()).Version > before);
	}

	[Fact]
	public async Task SettingsAreNotToldToOperators()
	{
		var server = StartServer();
		var (owner, ownerToken) = await PairOwnerWithToken(server);
		var (_, operatorToken) = await PairOperatorWithToken(server);
		var bot = await BotClient.Create(server, owner, Settings);
		await using var asOwner = await EventClient.Connect(server, ownerToken);
		await using var asOperator = await EventClient.Connect(server, operatorToken);
		await asOwner.Join(bot.Id);
		await asOperator.Join(bot.Id);

		using var changed = await bot.Put("settings", new { serverAddress = "ts.example.net", nickname = "Radio" });

		var settings = await asOwner.Next<BotSettingsChanged>();
		var state = await asOwner.Next<BotStateChanged>();
		Assert.Equal("Radio", settings.Settings.Nickname);
		Assert.Equal("Radio", state.Nickname);
		Assert.True(state.Version > settings.Version);
		// The operator's first event is the one that comes after the settings.
		Assert.Equal(state, await asOperator.Next<BotStateChanged>());
	}

	[Fact]
	public async Task NoEventContainsASecret()
	{
		var server = StartServer();
		var (owner, token) = await PairOwnerWithToken(server);
		var bot = await BotClient.Create(server, owner, new
		{
			serverAddress = "ts.example.net", nickname = "Music", serverPassword = "server-pw", channelPassword = "channel-pw",
		});
		await using var events = await EventClient.Connect(server, token);
		await events.Join(bot.Id);

		using var changed = await bot.Put("settings", new
		{
			serverAddress = "ts.example.net", nickname = "Radio", serverPassword = "new-server-pw", channelPassword = "new-channel-pw",
		});
		using var imported = await bot.Put("identity", new { identity = Identity, keyOffset = KeyOffset });
		await events.Next<BotSettingsChanged>();
		await events.Next<BotStateChanged>();
		await events.Next<BotSettingsChanged>();

		foreach (var secret in new[] { "server-pw", "channel-pw", Identity })
			Assert.DoesNotContain(events.Raw, message => message.Contains(secret, StringComparison.Ordinal));
	}

	/// <summary>What the core hands to the event port has no secrets in it, so that no adapter can pass them on.</summary>
	[Fact]
	public async Task NoEventOfTheCoreCarriesASecret()
	{
		var server = StartServer();
		var bot = await BotClient.Create(server, await PairOwner(server), new
		{
			serverAddress = "ts.example.net", nickname = "Music", serverPassword = "server-pw", channelPassword = "channel-pw",
		});

		using var changed = await bot.Put("settings", new { serverAddress = "ts.example.net", nickname = "Radio" });
		changed.EnsureSuccessStatusCode();

		Assert.Contains(server.BotEvents.Published, change => change is Core.Bots.BotEvent.SettingsChanged);
		Assert.All(server.BotEvents.Published, change => Assert.False(HoldsASecret(change), $"{change} holds a secret"));
	}

	[Fact]
	public async Task RoleIsCheckedWhenAnEventIsSent()
	{
		var server = StartServer();
		var (owner, _) = await PairOwnerWithToken(server);
		var device = await server.Pair(server.PrintedCode());
		var bot = await BotClient.Create(server, owner, Settings);
		await using var events = await EventClient.Connect(server, device.Token);
		await events.Join(bot.Id);

		ChangeDevice($"UPDATE devices SET role = 'Operator' WHERE id = '{device.DeviceId}'");
		using var changed = await bot.Put("settings", new { serverAddress = "ts.example.net", nickname = "Radio" });

		Assert.Equal("Radio", (await events.Next<BotStateChanged>()).Nickname);
	}

	[Fact]
	public async Task DeviceThatIsNoLongerPairedIsDroppedWithTheNextEvent()
	{
		var server = StartServer();
		var (owner, _) = await PairOwnerWithToken(server);
		var device = await server.Pair(await PairCommandCode());
		var bot = await BotClient.Create(server, owner, Settings);
		await using var events = await EventClient.Connect(server, device.Token);
		await events.Join(bot.Id);

		ChangeDevice($"DELETE FROM devices WHERE id = '{device.DeviceId}'");
		using var connecting = await bot.Connect();

		await events.Closed;
		Assert.Empty(events.Raw);
	}

	[Fact]
	public async Task DeviceThatIsNoLongerPairedCannotJoin()
	{
		var server = StartServer();
		var (owner, _) = await PairOwnerWithToken(server);
		var device = await server.Pair(await PairCommandCode());
		var bot = await BotClient.Create(server, owner, Settings);
		await using var events = await EventClient.Connect(server, device.Token);

		ChangeDevice($"DELETE FROM devices WHERE id = '{device.DeviceId}'");

		await Assert.ThrowsAnyAsync<Exception>(() => events.Join(bot.Id));
		await events.Closed;
	}

	[Fact]
	public async Task ClientThatDoesNotReadHoldsUpNobodyAndIsDropped()
	{
		var server = StartServer();
		var (owner, token) = await PairOwnerWithToken(server);
		var bot = await BotClient.Create(server, owner, Settings);
		await using var reading = await EventClient.Connect(server, token);
		await reading.Join(bot.Id);
		using var stalled = server.CreateClientWithToken(token);
		var stalledId = await JoinWithoutReading(stalled, bot.Id);

		// Far more than fits into the buffers of the stalled connection.
		for (var i = 0; i < 400; i++)
		{
			using var connecting = await bot.Connect();
			using var stopped = await bot.Disconnect();
			// The client that reads keeps up, however slowly the server sends.
			var version = (await stopped.Read<BotState>()).Version;
			while ((await reading.Next<BotStateChanged>()).Version < version)
			{
			}
		}

		Assert.True(await IsDropped(stalled, stalledId));
	}

	[Fact]
	public async Task UnknownBotCannotBeJoined()
	{
		var server = StartServer();
		var device = await server.Pair(server.PrintedCode());
		await using var events = await EventClient.Connect(server, device.Token);

		var error = await Assert.ThrowsAsync<HubException>(() => events.Join(Guid.NewGuid()));

		Assert.Contains("There is no such bot.", error.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("wrong-token")]
	public async Task ConnectionWithoutValidTokenIsRejected(string? token)
	{
		var server = StartServer();
		await server.Pair(server.PrintedCode());

		foreach (var transport in new[] { HttpTransportType.WebSockets, HttpTransportType.ServerSentEvents, HttpTransportType.LongPolling })
		{
			var error = await Assert.ThrowsAsync<HttpRequestException>(() => EventClient.Connect(server, token, transport));
			Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
		}
	}

	[Fact]
	public async Task ConnectionWithATokenIsAccepted()
	{
		var server = StartServer();
		var device = await server.Pair(server.PrintedCode());

		await using var client = await EventClient.Connect(server, device.Token);
	}

	// Test server of ASP.NET Core: "Incomplete handshake, status code: 401"
	[Fact]
	public async Task WebSocketWithoutNegotiationNeedsATokenToo()
	{
		var server = StartServer();

		var error = await Assert.ThrowsAnyAsync<Exception>(() => EventClient.Connect(server, "wrong-token", skipNegotiation: true));

		Assert.Contains("401", error.ToString(), StringComparison.Ordinal);
	}

	/// <summary>Addresses end up in logs.</summary>
	[Fact]
	public async Task TokenInTheAddressIsNotAccepted()
	{
		var server = StartServer();
		var device = await server.Pair(server.PrintedCode());

		var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
			EventClient.Connect(server, null, query: $"?access_token={device.Token}"));

		Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
	}

	/// <summary>
	/// Changes a device behind the back of the server. The API cannot demote, and a revocation through it closes the
	/// connections at once, so these tests check what holds when the server is not told.
	/// </summary>
	private void ChangeDevice(string sql)
	{
		using var connection = new SqliteConnection($"Data Source={Path.Combine(DataDirectory, "fossegrim.db")};Pooling=False");
		connection.Open();
		using var command = connection.CreateCommand();
		command.CommandText = sql;
		Assert.Equal(1, command.ExecuteNonQuery());
	}

	private static bool HoldsASecret(object? value) => value switch
	{
		null or string or ValueType => false,
		Core.Bots.Secret => true,
		System.Collections.IEnumerable items => items.Cast<object?>().Any(HoldsASecret),
		_ => value.GetType().GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
			.Where(property => property.GetIndexParameters().Length == 0)
			.Any(property => HoldsASecret(property.GetValue(value))),
	};

	/// <summary>Joins a bot over long polling and then stops polling. Returns the ID of the connection.</summary>
	private static async Task<string> JoinWithoutReading(HttpClient client, Guid botId)
	{
		using var negotiation = await client.Post($"{EventClient.Path}/negotiate?negotiateVersion=1");
		var id = (await negotiation.Read<JsonElement>()).GetProperty("connectionToken").GetString();
		var path = $"{EventClient.Path}?id={id}";
		using var started = await client.GetAsync(path, TestContext.Current.CancellationToken);
		started.EnsureSuccessStatusCode();
		await Send($$"""{"protocol":"json","version":1}""");
		await Send($$"""{"type":1,"invocationId":"1","target":"JoinBot","arguments":["{{botId}}"]}""");
		var received = "";
		while (!received.Contains("\"invocationId\":\"1\"", StringComparison.Ordinal))
		{
			using var poll = await client.GetAsync(path, TestContext.Current.CancellationToken);
			received += await poll.Text();
		}
		Assert.DoesNotContain("error", received, StringComparison.Ordinal);
		return id!;

		async Task Send(string message)
		{
			using var content = new StringContent(message + '\u001e');
			using var response = await client.PostAsync(path, content, TestContext.Current.CancellationToken);
			response.EnsureSuccessStatusCode();
		}
	}

	/// <summary>Reads what is left for a long polling connection and tells whether the server ends it then.</summary>
	private static async Task<bool> IsDropped(HttpClient client, string connectionId)
	{
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		patience.CancelAfter(TimeSpan.FromSeconds(10));
		while (true)
		{
			using var poll = await client.GetAsync($"{EventClient.Path}?id={connectionId}", patience.Token);
			if (poll.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.NotFound)
				return true;
			poll.EnsureSuccessStatusCode();
		}
	}
}
