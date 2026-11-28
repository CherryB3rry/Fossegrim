using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fossegrim.Contracts;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Fossegrim.Server.Tests;

/// <summary>Owners add, manage and revoke devices.</summary>
public sealed class DeviceTests : ServerTest
{
	[Theory]
	[InlineData("operator", DeviceRole.Operator)]
	[InlineData("owner", DeviceRole.Owner)]
	public async Task OwnerCreatesACodeForAnotherDevice(string role, DeviceRole expected)
	{
		var server = StartServer();
		using var owner = await PairOwner(server);

		using var response = await owner.Post("/api/v1/pairing-codes", new { role });
		var code = await response.Read<PairingCodeResponse>();
		var paired = await server.Pair(code.Code, "Second PC");

		Assert.Equal(expected, code.Role);
		Assert.Equal(expected, paired.Role);
	}

	[Fact]
	public async Task CodeComesWithItsLinkAndExpiry()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);

		using var response = await owner.Post("/api/v1/pairing-codes", new { role = "operator" });
		var code = await response.Read<PairingCodeResponse>();

		Assert.Equal(code.Code, InMemoryServer.CodeIn(code.Link));
		Assert.Equal(Clock.GetUtcNow() + TimeSpan.FromMinutes(10), code.ExpiresAt);
	}

	[Fact]
	public async Task CodeWithoutRoleIsForAnOperator()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);

		using var response = await owner.Post("/api/v1/pairing-codes");
		var code = await response.Read<PairingCodeResponse>();

		Assert.Equal(DeviceRole.Operator, (await server.Pair(code.Code)).Role);
	}

	[Fact]
	public async Task OwnerSeesAllDevicesWithNameRoleAndLastSeen()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var pairedAt = Clock.GetUtcNow();
		Clock.Advance(TimeSpan.FromMinutes(1));
		var laptop = await server.Pair(await PairCommandCode(), "Laptop");

		var list = await owner.Get<DeviceList>("/api/v1/devices");

		var device = Assert.Single(list.Devices, device => device.Id == laptop.DeviceId);
		Assert.Equal(new PairedDevice(laptop.DeviceId, "Laptop", DeviceRole.Operator, pairedAt.AddMinutes(1), pairedAt.AddMinutes(1)), device);
		Assert.Equal(2, list.Devices.Count);
	}

	[Fact]
	public async Task DeviceIsSeenWhenItUsesItsToken()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var laptop = await server.Pair(await PairCommandCode(), "Laptop");

		Clock.Advance(TimeSpan.FromHours(3));
		Assert.True(await server.Accepts(laptop.Token));

		Assert.Equal(Clock.GetUtcNow(), (await Device(owner, laptop.DeviceId)).LastSeen);
	}

	[Fact]
	public async Task LastSeenIsWrittenAtMostEveryFiveMinutes()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var laptop = await server.Pair(await PairCommandCode(), "Laptop");
		Clock.Advance(TimeSpan.FromHours(1));
		await server.Accepts(laptop.Token);
		var seen = Clock.GetUtcNow();

		Clock.Advance(TimeSpan.FromMinutes(5) - TimeSpan.FromMilliseconds(1));
		await server.Accepts(laptop.Token);
		Assert.Equal(seen, (await Device(owner, laptop.DeviceId)).LastSeen);

		Clock.Advance(TimeSpan.FromMilliseconds(1));
		await server.Accepts(laptop.Token);
		Assert.Equal(seen.AddMinutes(5), (await Device(owner, laptop.DeviceId)).LastSeen);
	}

	/// <summary>An app keeps one hub connection open for hours without sending its token again.</summary>
	[Fact]
	public async Task DeviceIsSeenWhenItsHubConnectionEnds()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var laptop = await server.Pair(await PairCommandCode(), "Laptop");
		var events = await EventClient.Connect(server, laptop.Token);

		Clock.Advance(TimeSpan.FromHours(2));
		await events.DisposeAsync();

		await Eventually(async () => (await Device(owner, laptop.DeviceId)).LastSeen == Clock.GetUtcNow());
	}

	[Fact]
	public async Task DevicesPairedBeforeLastSeenWasKeptWereLastSeenWhenTheyPaired()
	{
		var first = StartServer();
		var owner = await first.Pair(first.PrintedCode());
		var pairedAt = Clock.GetUtcNow();
		first.Dispose();
		// The schema of the version that did not keep "last seen" yet.
		Sql("""
			ALTER TABLE devices DROP COLUMN last_seen;
			ALTER TABLE bots DROP COLUMN should_connect;
			ALTER TABLE bots DROP COLUMN last_channel;
			DROP TABLE queue_items;
			ALTER TABLE server_settings DROP COLUMN playlist_limit;
			ALTER TABLE server_settings DROP COLUMN yt_dlp_source;
			ALTER TABLE server_settings DROP COLUMN yt_dlp_path;
			ALTER TABLE server_settings DROP COLUMN yt_dlp_updates;
			ALTER TABLE server_settings DROP COLUMN deno_path;
			ALTER TABLE server_settings DROP COLUMN now_playing_message;
			ALTER TABLE server_settings DROP COLUMN language;
			DROP TABLE history;
			ALTER TABLE bots DROP COLUMN chat_control;
			ALTER TABLE bots DROP COLUMN channel_only;
			ALTER TABLE bots DROP COLUMN listeners_may_play;
			DROP TABLE dj_groups;
			DROP TABLE dj_users;
			PRAGMA user_version = 4;
			""");
		Clock.Advance(TimeSpan.FromMinutes(1));

		var server = StartServer();
		using var client = server.CreateClientWithToken(owner.Token);

		var device = Assert.Single((await client.Get<DeviceList>("/api/v1/devices")).Devices);
		Assert.Equal(pairedAt, device.LastSeen);
	}

	[Fact]
	public async Task OwnerRenamesADevice()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var laptop = await server.Pair(await PairCommandCode(), "Laptop");

		using var response = await owner.Patch($"/api/v1/devices/{laptop.DeviceId}", new { name = "Work laptop" });

		Assert.Equal("Work laptop", (await response.Read<PairedDevice>()).Name);
		Assert.Equal("Work laptop", (await Device(owner, laptop.DeviceId)).Name);
		Assert.Equal(DeviceRole.Operator, (await Device(owner, laptop.DeviceId)).Role);
	}

	[Fact]
	public async Task OwnerPromotesADeviceToOwner()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var laptop = await server.Pair(await PairCommandCode(), "Laptop");

		using var response = await owner.Patch($"/api/v1/devices/{laptop.DeviceId}", new { role = "owner" });

		Assert.Equal(DeviceRole.Owner, (await response.Read<PairedDevice>()).Role);
		Assert.Equal("Laptop", (await Device(owner, laptop.DeviceId)).Name);
		using var promoted = server.CreateClientWithToken(laptop.Token);
		using var asOwner = await promoted.GetAsync("/api/v1/devices", TestContext.Current.CancellationToken);
		Assert.Equal(HttpStatusCode.OK, asOwner.StatusCode);
	}

	[Fact]
	public async Task EveryDeviceKnowsItsOwnRoleAfterAPromotion()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var laptop = await server.Pair(await PairCommandCode(), "Laptop");
		using var asLaptop = server.CreateClientWithToken(laptop.Token);

		var before = await asLaptop.Get<PairedDevice>("/api/v1/devices/me");
		using var promoted = await owner.Patch($"/api/v1/devices/{laptop.DeviceId}", new { role = "owner" });
		var after = await asLaptop.Get<PairedDevice>("/api/v1/devices/me");

		Assert.Equal((laptop.DeviceId, "Laptop", DeviceRole.Operator), (before.Id, before.Name, before.Role));
		Assert.Equal(DeviceRole.Owner, after.Role);
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("Bad\nname")]
	public async Task InvalidNameIsRefused(string name)
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var laptop = await server.Pair(await PairCommandCode(), "Laptop");

		using var response = await owner.Patch($"/api/v1/devices/{laptop.DeviceId}", new { name });

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
		Assert.Equal("Laptop", (await Device(owner, laptop.DeviceId)).Name);
	}

	[Fact]
	public async Task NameIsTrimmed()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var laptop = await server.Pair(await PairCommandCode(), "Laptop");

		using var response = await owner.Patch($"/api/v1/devices/{laptop.DeviceId}", new { name = "  Work laptop " });

		Assert.Equal("Work laptop", (await Device(owner, laptop.DeviceId)).Name);
	}

	[Fact]
	public async Task UnknownDeviceIsNotFound()
	{
		using var owner = await PairOwner(StartServer());

		using var changed = await owner.Patch($"/api/v1/devices/{Guid.NewGuid()}", new { name = "Laptop" });
		using var revoked = await owner.Delete($"/api/v1/devices/{Guid.NewGuid()}");

		Assert.Equal(HttpStatusCode.NotFound, changed.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, revoked.StatusCode);
	}

	/// <summary>Demoting is not offered: revoking and pairing again does the same and cannot leave the server without an Owner.</summary>
	[Fact]
	public async Task OwnerCannotBeMadeAnOperator()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var second = await server.Pair(await PairCommandCode("--owner"), "Second owner");

		using var response = await owner.Patch($"/api/v1/devices/{second.DeviceId}", new { role = "operator" });

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.Equal(DeviceRole.Owner, (await Device(owner, second.DeviceId)).Role);
	}

	[Fact]
	public async Task OperatorStaysAnOperator()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var laptop = await server.Pair(await PairCommandCode(), "Laptop");

		using var response = await owner.Patch($"/api/v1/devices/{laptop.DeviceId}", new { role = "operator" });

		Assert.Equal(DeviceRole.Operator, (await response.Read<PairedDevice>()).Role);
	}

	[Fact]
	public async Task RevokedTokenStopsWorkingAtOnce()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var laptop = await server.Pair(await PairCommandCode(), "Laptop");

		using var response = await owner.Delete($"/api/v1/devices/{laptop.DeviceId}");

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.False(await server.Accepts(laptop.Token));
		Assert.DoesNotContain((await owner.Get<DeviceList>("/api/v1/devices")).Devices, device => device.Id == laptop.DeviceId);
	}

	[Fact]
	public async Task OpenHubConnectionOfARevokedDeviceIsClosedAtOnce()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		var laptop = await server.Pair(await PairCommandCode(), "Laptop");
		await using var events = await EventClient.Connect(server, laptop.Token);

		using var response = await owner.Delete($"/api/v1/devices/{laptop.DeviceId}");

		await events.Closed;
	}

	/// <summary>Without an Owner nobody could manage the server from the app. The pair command would be the only way back.</summary>
	[Fact]
	public async Task LastOwnerCannotBeRevoked()
	{
		var server = StartServer();
		var owner = await server.Pair(server.PrintedCode());
		using var client = server.CreateClientWithToken(owner.Token);
		await server.Pair(await PairCommandCode(), "Laptop");

		using var response = await client.Delete($"/api/v1/devices/{owner.DeviceId}");

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
		Assert.True(await server.Accepts(owner.Token));
	}

	[Fact]
	public async Task OwnerMayRevokeItselfWhileThereIsAnotherOwner()
	{
		var server = StartServer();
		var owner = await server.Pair(server.PrintedCode());
		using var client = server.CreateClientWithToken(owner.Token);
		var second = await server.Pair(await PairCommandCode("--owner"), "Second owner");

		using var response = await client.Delete($"/api/v1/devices/{owner.DeviceId}");

		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.False(await server.Accepts(owner.Token));
		using var remaining = server.CreateClientWithToken(second.Token);
		using var lastOne = await remaining.Delete($"/api/v1/devices/{second.DeviceId}");
		Assert.Equal(HttpStatusCode.Conflict, lastOne.StatusCode);
	}

	[Theory]
	[InlineData("POST", "/api/v1/pairing-codes", """{"role":"operator"}""")]
	[InlineData("POST", "/api/v1/pairing-codes", """{"role":"owner"}""")]
	[InlineData("GET", "/api/v1/devices", null)]
	[InlineData("PATCH", "/api/v1/devices/{owner}", """{"name":"Mine now"}""")]
	[InlineData("PATCH", "/api/v1/devices/{self}", """{"role":"owner"}""")]
	[InlineData("PATCH", "/api/v1/devices/{unknown}", """{"name":"Probe"}""")]
	[InlineData("DELETE", "/api/v1/devices/{owner}", null)]
	[InlineData("DELETE", "/api/v1/devices/{self}", null)]
	public async Task OperatorIsForbidden(string method, string path, string? body)
	{
		var server = StartServer();
		var owner = await server.Pair(server.PrintedCode());
		var (operatorClient, _) = await PairOperatorWithToken(server);
		using var client = operatorClient;
		using var ownerClient = server.CreateClientWithToken(owner.Token);
		var self = (await ownerClient.Get<DeviceList>("/api/v1/devices")).Devices.Single(device => device.Id != owner.DeviceId).Id;
		using var request = new HttpRequestMessage(new HttpMethod(method), path
			.Replace("{owner}", owner.DeviceId.ToString(), StringComparison.Ordinal)
			.Replace("{self}", self.ToString(), StringComparison.Ordinal)
			.Replace("{unknown}", Guid.NewGuid().ToString(), StringComparison.Ordinal));
		if (body is not null)
			request.Content = new StringContent(body, Encoding.UTF8, "application/json");

		using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
		var devices = (await ownerClient.Get<DeviceList>("/api/v1/devices")).Devices;
		Assert.Equal(["Test PC", "Test PC"], devices.Select(device => device.Name));
		Assert.Equal([DeviceRole.Owner, DeviceRole.Operator], devices.Select(device => device.Role));
	}

	[Fact]
	public async Task OwnersHearOfEveryChangeWithTheFullList()
	{
		var server = StartServer();
		var (owner, token) = await PairOwnerWithToken(server);
		await using var events = await EventClient.Connect(server, token);
		var before = (await owner.Get<DeviceList>("/api/v1/devices")).Version;

		var laptop = await server.Pair(await PairCommandCode(), "Laptop");
		var paired = await events.Next<DevicesChanged>();
		using var renamed = await owner.Patch($"/api/v1/devices/{laptop.DeviceId}", new { name = "Work laptop" });
		var afterRename = await events.Next<DevicesChanged>();
		using var promoted = await owner.Patch($"/api/v1/devices/{laptop.DeviceId}", new { role = "owner" });
		var afterPromotion = await events.Next<DevicesChanged>();
		using var revoked = await owner.Delete($"/api/v1/devices/{laptop.DeviceId}");
		var afterRevocation = await events.Next<DevicesChanged>();

		Assert.Equal(["Test PC", "Laptop"], paired.Devices.Select(device => device.Name));
		Assert.Equal(["Test PC", "Work laptop"], afterRename.Devices.Select(device => device.Name));
		Assert.Equal(DeviceRole.Owner, afterPromotion.Devices[1].Role);
		Assert.Equal(["Test PC"], afterRevocation.Devices.Select(device => device.Name));
		Assert.Equal(
			[before + 1, before + 2, before + 3, before + 4],
			new[] { paired, afterRename, afterPromotion, afterRevocation }.Select(change => change.Version));
		var list = await owner.Get<DeviceList>("/api/v1/devices");
		Assert.Equal(list.Version, afterRevocation.Version);
		Assert.Equal(list.Devices, afterRevocation.Devices);
	}

	[Fact]
	public async Task DeviceChangesAreNotToldToOperators()
	{
		var server = StartServer();
		var (owner, ownerToken) = await PairOwnerWithToken(server);
		var (_, operatorToken) = await PairOperatorWithToken(server);
		await using var asOperator = await EventClient.Connect(server, operatorToken);
		await using var asOwner = await EventClient.Connect(server, ownerToken);

		var laptop = await server.Pair(await PairCommandCode(), "Laptop");
		await asOwner.Next<DevicesChanged>();
		// The bot event goes through the same queue, after the device change if that had been sent.
		var bot = await BotClient.Create(server, owner, new { serverAddress = "ts.example.net", nickname = "Music" });
		await asOperator.Join(bot.Id);
		using var connecting = await bot.Connect();

		await asOperator.Next<BotStateChanged>();
		Assert.DoesNotContain(asOperator.Raw, message => message.Contains(laptop.DeviceId.ToString(), StringComparison.Ordinal));
	}

	[Fact]
	public async Task DeviceChangeContainsNoTokenAndNoHash()
	{
		var server = StartServer();
		var (_, token) = await PairOwnerWithToken(server);
		await using var events = await EventClient.Connect(server, token);

		var laptop = await server.Pair(await PairCommandCode(), "Laptop");
		await events.Next<DevicesChanged>();

		var message = Assert.Single(events.Raw);
		foreach (var secret in new[] { token, laptop.Token }.SelectMany(secret => new[] { secret, Sha256(secret) }))
			Assert.DoesNotContain(secret, message, StringComparison.OrdinalIgnoreCase);
		var device = JsonDocument.Parse(message).RootElement.GetProperty("devices")[1];
		Assert.Equal(["id", "name", "role", "pairedAt", "lastSeen"], device.EnumerateObject().Select(property => property.Name));
	}

	[Fact]
	public async Task ManagementIsLoggedWithoutCodesOrTokens()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		using var trace = await owner.Put("/api/v1/server/settings", new { logging = new { level = "trace" } });
		trace.EnsureSuccessStatusCode();

		using var created = await owner.Post("/api/v1/pairing-codes", new { role = "owner" });
		var code = await created.Read<PairingCodeResponse>();
		var laptop = await server.Pair(code.Code, "Laptop");
		using var renamed = await owner.Patch($"/api/v1/devices/{laptop.DeviceId}", new { name = "Work laptop" });
		using var revoked = await owner.Delete($"/api/v1/devices/{laptop.DeviceId}");

		var information = server.Logs.Entries.Where(entry => entry.Level == LogLevel.Information).Select(entry => entry.Message).ToList();
		Assert.Contains(information, message => message.Contains("pairing code", StringComparison.Ordinal) && message.Contains("Owner", StringComparison.Ordinal));
		Assert.Contains(information, message => message.Contains("Work laptop", StringComparison.Ordinal) && message.Contains(laptop.DeviceId.ToString(), StringComparison.Ordinal));
		Assert.Contains(information, message => message.Contains("revoked", StringComparison.Ordinal) && message.Contains("Work laptop", StringComparison.Ordinal));
		foreach (var secret in new[] { code.Code, code.Code.Replace("-", "", StringComparison.Ordinal), laptop.Token })
			Assert.DoesNotContain(server.Logs.Entries, entry => entry.Everything.Contains(secret, StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>For what the server does on its own after a client has gone.</summary>
	private static async Task Eventually(Func<Task<bool>> condition)
	{
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		patience.CancelAfter(TimeSpan.FromSeconds(10));
		while (!await condition())
			await Task.Delay(5, patience.Token);
	}

	private void Sql(string sql)
	{
		using var connection = new SqliteConnection($"Data Source={Path.Combine(DataDirectory, "fossegrim.db")};Pooling=False");
		connection.Open();
		using var command = connection.CreateCommand();
		command.CommandText = sql;
		command.ExecuteNonQuery();
	}

	private static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

	private static async Task<PairedDevice> Device(HttpClient owner, Guid id) =>
		Assert.Single((await owner.Get<DeviceList>("/api/v1/devices")).Devices, device => device.Id == id);
}
