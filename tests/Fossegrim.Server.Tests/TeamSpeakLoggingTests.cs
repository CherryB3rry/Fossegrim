using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Fossegrim.Contracts;
using Microsoft.Extensions.Logging;
using TSLib.Commands;
using TSLib.Full;
using TSLib.Testing;

namespace Fossegrim.Server.Tests;

/// <summary>TSLib logs to one place for the whole process, so only one server at a time may connect bots through it.</summary>
[CollectionDefinition(nameof(TeamSpeakLoggingTests), DisableParallelization = true)]
public sealed class TeamSpeakLoggingCollection;

[Collection(nameof(TeamSpeakLoggingTests))]
public sealed class TeamSpeakLoggingTests : ServerTest
{
	private const string ServerPassword = "server pw/Sekret1";
	private const string ChangedServerPassword = "changed server pw Sekret2";
	private const string ChannelPassword = "channel pw|Sekret3";
	private const string NotAnIdentity = "not an identity Sekret4";
	private const string Garbage = "garbage Sekret5";

	private static readonly IdentityData ImportedIdentity = IdentityData.GenerateNewIdentity(8);

	[Fact]
	public async Task TeamSpeakLogsAreInTheSameOutput()
	{
		await using var teamSpeak = FakeTeamSpeakServer.Start();
		var server = StartServer(realVoice: true);
		using var owner = await PairOwner(server);
		using var _ = await Put(owner, "/api/v1/server/settings", """{"logging":{"level":"debug"}}""");
		var bot = await BotClient.Create(server, owner, new { serverAddress = teamSpeak.Address, nickname = "Music" });

		await ConnectAndDisconnect(bot);
		server.Dispose();

		Assert.Contains(server.Logs.Entries, entry => entry.Category.StartsWith("TSLib.", StringComparison.Ordinal));
		Assert.Matches(@"(?m)^\S+ dbug  TSLib\.\S+: \[O\] clientinit ", await LogFiles());
	}

	[Fact]
	public async Task NoSecretIsLoggedAtAnyLevel()
	{
		var cancellation = TestContext.Current.CancellationToken;
		await using var teamSpeak = FakeTeamSpeakServer.Start();
		var server = StartServer(realVoice: true);
		var ownerCode = server.PrintedCode();
		var owner = await server.Pair(ownerCode);
		using var ownerClient = server.CreateClientWithToken(owner.Token);
		using var _ = await Put(ownerClient, "/api/v1/server/settings", """{"logging":{"level":"trace"}}""");
		using var usedCode = await server.PostPairing(ownerCode);
		Assert.Equal(HttpStatusCode.Forbidden, usedCode.StatusCode);
		var operatorCode = await PairCommandCode();
		var @operator = await server.Pair(operatorCode);

		// Tokens that are almost right, and in places where nobody should send them.
		await Send(server, HttpMethod.Get, "/api/v1/bots", $"Bearer {owner.Token}x");
		await Send(server, HttpMethod.Get, "/api/v1/bots", $"Bearer {owner.Token} {@operator.Token}");
		await Send(server, HttpMethod.Get, "/api/v1/bots", $"Bearer{owner.Token}");
		await Send(server, HttpMethod.Get, $"/api/v1/bots?access_token={owner.Token}", null);

		// Bot settings, passwords and identities, also in requests that are refused.
		var bot = await BotClient.Create(server, ownerClient, new
		{
			serverAddress = teamSpeak.Address,
			nickname = "Music",
			channel = "Lobby",
			serverPassword = ServerPassword,
			channelPassword = ChannelPassword,
		});
		var botId = (await bot.State()).Id;
		await using var events = await EventClient.Connect(server, owner.Token);
		await events.Join(botId);
		await Assert.ThrowsAnyAsync<Exception>(() => EventClient.Connect(server, $"{owner.Token}x", skipNegotiation: true));
		await Assert.ThrowsAnyAsync<Exception>(() => EventClient.Connect(server, null, query: $"?access_token={owner.Token}"));
		var createdIdentity = await File.ReadAllTextAsync(
			Path.Combine(DataDirectory, "secrets", $"bot-{botId}-identity"), cancellation);
		using (var tooLong = await bot.Put("settings", new { serverAddress = teamSpeak.Address, nickname = "Music", serverPassword = new string('x', 300) + Garbage }))
			Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
		using (var malformed = await Put(ownerClient, $"{bot.Path}/settings", $$"""{"serverPassword":"{{Garbage}}", """))
			Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
		using (var invalid = await bot.Put("identity", new { identity = NotAnIdentity }))
			Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
		using (var imported = await bot.Put("identity", new { identity = ImportedIdentity.ToTsIdentity() }))
			Assert.Equal(HttpStatusCode.NoContent, imported.StatusCode);
		using (var changed = await bot.Put("settings", new
		{
			serverAddress = teamSpeak.Address,
			nickname = "Music",
			channel = "Lobby",
			serverPassword = ChangedServerPassword,
		}))
			Assert.Equal(HttpStatusCode.OK, changed.StatusCode);

		await ConnectAndDisconnect(bot);
		await events.Next<BotSettingsChanged>();
		Assert.Contains(
			TsString.Escape(TsCrypt.HashPassword(ChangedServerPassword)), await teamSpeak.Received("clientinit", cancellation));

		// An error that the server does not handle, while it stores secrets.
		Directory.Delete(Path.Combine(DataDirectory, "secrets"), recursive: true);
		using (var failed = await bot.Put("settings", new { serverAddress = teamSpeak.Address, nickname = "Music", serverPassword = Garbage }))
			Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
		server.Dispose();

		Assert.Contains(server.Logs.Entries, entry => entry.Level == LogLevel.Trace && entry.Category.StartsWith("TSLib."));
		Assert.Contains(server.Logs.Entries, entry => entry.Level == LogLevel.Error);
		string[] secrets =
		[
			owner.Token,
			@operator.Token,
			ServerPassword,
			TsCrypt.HashPassword(ServerPassword),
			ChangedServerPassword,
			TsCrypt.HashPassword(ChangedServerPassword),
			ChannelPassword,
			TsCrypt.HashPassword(ChannelPassword),
			NotAnIdentity,
			Garbage,
			.. IdentityForms(createdIdentity),
			.. IdentityForms(ImportedIdentity.ToTsIdentity()),
		];
		string[] codes = [ownerCode, ownerCode.Replace("-", ""), operatorCode, operatorCode.Replace("-", "")];
		foreach (var entry in server.Logs.Entries)
		{
			var secret = SecretForms.FindIn(entry.Everything, [.. secrets, .. codes]);
			Assert.True(secret is null, $"'{secret}' is in: {entry.Message}");
		}
		Assert.Null(SecretForms.FindIn(await LogFiles(), [.. secrets, .. codes]));
		// The console shows the pairing link on purpose, and nothing else that is secret.
		Assert.Contains(ownerCode, server.Output);
		Assert.Null(SecretForms.FindIn(server.Output, secrets));
	}

	/// <summary>The real program in a process of its own, to see everything it writes to the console.</summary>
	[Fact]
	public async Task ConsoleOfTheProgramShowsNoSecret()
	{
		var cancellation = TestContext.Current.CancellationToken;
		await using var teamSpeak = FakeTeamSpeakServer.Start();
		using var program = ProgramRun.Start(["--data-dir", DataDirectory, "--listen", "127.0.0.1:0"]);
		var link = await program.WaitFor(@"fossegrim://(?<host>[^/]+)/pair\?code=(?<code>[^\s&]+)", cancellation);
		var code = link.Groups["code"].Value;
		using var anonymous = new HttpClient { BaseAddress = new Uri($"http://{link.Groups["host"].Value}") };
		using var pairing = await anonymous.PostAsJsonAsync("/api/v1/pairing", new { code, deviceName = "Laptop" }, cancellation);
		var token = (await pairing.Read<PairingResponse>()).Token;
		using var owner = new HttpClient { BaseAddress = anonymous.BaseAddress };
		owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
		using var _ = await Put(owner, "/api/v1/server/settings", """{"logging":{"level":"trace"}}""");
		var bot = await BotClient.Create(owner, new
		{
			serverAddress = teamSpeak.Address,
			nickname = "Music",
			serverPassword = ServerPassword,
			channelPassword = ChannelPassword,
		});
		using (var imported = await bot.Put("identity", new { identity = ImportedIdentity.ToTsIdentity() }))
			Assert.Equal(HttpStatusCode.NoContent, imported.StatusCode);
		await ConnectAndDisconnect(bot);
		await program.WaitFor(@"ChangeState Disconnecting -> Disconnected", cancellation);
		var (output, error) = program.Stop();

		Assert.Contains(code, output);
		Assert.Matches(@"trce: TSLib\.", output);
		Assert.Contains("Paired a new Owner device named Laptop", output);
		string[] secrets =
		[
			token,
			ServerPassword,
			TsCrypt.HashPassword(ServerPassword),
			ChannelPassword,
			TsCrypt.HashPassword(ChannelPassword),
			.. IdentityForms(ImportedIdentity.ToTsIdentity()),
		];
		Assert.Null(SecretForms.FindIn(output, secrets));
		Assert.Null(SecretForms.FindIn(error, [.. secrets, code]));
		Assert.Null(SecretForms.FindIn(await LogFiles(), [.. secrets, code, code.Replace("-", "")]));
	}

	private static async Task ConnectAndDisconnect(BotClient bot)
	{
		using (var connect = await bot.Connect())
			connect.EnsureSuccessStatusCode();
		await bot.Reaches(ConnectionState.Connected);
		using (var disconnect = await bot.Disconnect())
			disconnect.EnsureSuccessStatusCode();
		await bot.Reaches(ConnectionState.Stopped);
	}

	private static IEnumerable<string> IdentityForms(string tsIdentity)
	{
		var identity = IdentityData.FromTsIdentity(tsIdentity).Unwrap();
		return [tsIdentity, identity.PrivateKeyString, identity.PublicKeyString, identity.PublicAndPrivateKeyString];
	}

	private async Task<string> LogFiles()
	{
		var text = new StringBuilder();
		foreach (var file in Directory.GetFiles(Path.Combine(DataDirectory, "logs")))
			text.Append(await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
		return text.ToString();
	}

	private static async Task Send(InMemoryServer server, HttpMethod method, string path, string? authorization)
	{
		using var client = server.CreateClient();
		using var request = new HttpRequestMessage(method, path);
		if (authorization is not null)
			request.Headers.TryAddWithoutValidation("Authorization", authorization);
		using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
	}

	private static Task<HttpResponseMessage> Put(HttpClient client, string path, string body) =>
		client.PutAsync(path, new StringContent(body, Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken);
}
