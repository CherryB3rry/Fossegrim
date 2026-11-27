using System.Net;
using System.Text;
using System.Text.Json;

namespace Fossegrim.Server.Tests;

public sealed class ServerSettingsTests : ServerTest
{
	[Fact]
	public async Task NetworkAccessIsOffByDefault()
	{
		using var owner = await PairOwner(StartServer());

		Assert.Equal("""{"enabled":false,"active":false,"setAtStart":false}""", await NetworkAccess(owner));
	}

	[Fact]
	public async Task ChangeIsActiveAfterARestart()
	{
		var first = StartServer();
		using var owner = await PairOwner(first);

		using var response = await Put(owner, """{"networkAccess":{"enabled":true}}""");

		const string pending = """{"enabled":true,"active":false,"setAtStart":false}""";
		Assert.Equal(pending, await NetworkAccess(response));
		Assert.Equal(pending, await NetworkAccess(owner));

		first.Dispose();
		using var ownerAfterRestart = await PairOwner(StartServer());
		Assert.Equal("""{"enabled":true,"active":true,"setAtStart":false}""", await NetworkAccess(ownerAfterRestart));
	}

	[Theory]
	[InlineData("0.0.0.0:5443", "true")]
	[InlineData("127.0.0.1:5443", "false")]
	public async Task SettingsTellThatTheListenOptionDecides(string listen, string active)
	{
		using var owner = await PairOwner(StartServer(listen));

		Assert.Equal(
			$$$"""{"enabled":false,"active":{{{active}}},"setAtStart":true}""", await NetworkAccess(owner));
	}

	[Theory]
	[InlineData("{}")]
	[InlineData("""{"networkAccess":null}""")]
	[InlineData("""{"fromANewerClient":1}""")]
	public async Task WhatIsMissingStaysAsItIs(string change)
	{
		using var owner = await PairOwner(StartServer());
		using var first = await Put(owner, """{"networkAccess":{"enabled":true}}""");

		using var response = await Put(owner, change);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("""{"enabled":true,"active":false,"setAtStart":false}""", await NetworkAccess(owner));
	}

	[Theory]
	[InlineData("")]
	[InlineData("null")]
	[InlineData("""{"networkAccess":{}}""")]
	[InlineData("""{"networkAccess":{"enabled":null}}""")]
	[InlineData("""{"networkAccess":true}""")]
	public async Task MalformedChangeIsRefused(string change)
	{
		using var owner = await PairOwner(StartServer());

		using var response = await Put(owner, change);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
	}

	[Fact]
	public async Task OnlyOwnersMayReadAndChangeThem()
	{
		var server = StartServer();
		using var owner = await PairOwner(server);
		using var operatorDevice = await PairOperator(server);

		using var read = await operatorDevice.GetAsync("/api/v1/server/settings", TestContext.Current.CancellationToken);
		using var change = await Put(operatorDevice, """{"networkAccess":{"enabled":true}}""");
		using var otherOwnerOnly = await operatorDevice.Post("/api/v1/bots", new { serverAddress = "ts.example.net", nickname = "Music" });

		foreach (var response in new[] { read, change })
		{
			Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
			Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
			Assert.Equal(await Detail(otherOwnerOnly), await Detail(response));
		}
		Assert.Equal("""{"enabled":false,"active":false,"setAtStart":false}""", await NetworkAccess(owner));
	}

	[Fact]
	public async Task NoTokenNoSettings()
	{
		using var client = StartServer().CreateClient();

		using var read = await client.GetAsync("/api/v1/server/settings", TestContext.Current.CancellationToken);
		using var change = await Put(client, """{"networkAccess":{"enabled":true}}""");

		Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);
		Assert.Equal(HttpStatusCode.Unauthorized, change.StatusCode);
	}

	[Fact]
	public async Task PlaylistLimitIs100ByDefault()
	{
		using var owner = await PairOwner(StartServer());

		Assert.Equal("""{"limit":100}""", await Playlists(owner));
	}

	[Fact]
	public async Task PlaylistLimitIsKeptAcrossRestarts()
	{
		var first = StartServer();
		using var owner = await PairOwner(first);

		using var response = await Put(owner, """{"playlists":{"limit":25}}""");

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("""{"limit":25}""", await Section(response, "playlists"));
		first.Dispose();
		using var ownerAfterRestart = await PairOwner(StartServer());
		Assert.Equal("""{"limit":25}""", await Playlists(ownerAfterRestart));
	}

	[Theory]
	[InlineData("""{"playlists":{"limit":0}}""")]
	[InlineData("""{"playlists":{"limit":-1}}""")]
	[InlineData("""{"playlists":{"limit":1001}}""")]
	[InlineData("""{"playlists":{"limit":1.5}}""")]
	[InlineData("""{"playlists":{}}""")]
	[InlineData("""{"playlists":{"limit":"100"}}""")]
	public async Task PlaylistLimitOutsideOf1To1000IsRefused(string change)
	{
		using var owner = await PairOwner(StartServer());

		using var response = await Put(owner, change);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
		Assert.Equal("""{"limit":100}""", await Playlists(owner));
	}

	[Fact]
	public async Task NowPlayingMessageIsOnUntilAnOwnerTurnsItOff()
	{
		var first = StartServer();
		using var owner = await PairOwner(first);
		Assert.Equal("""{"enabled":true}""", await Section(await owner.GetAsync("/api/v1/server/settings",
			TestContext.Current.CancellationToken), "nowPlayingMessage"));

		using var response = await Put(owner, """{"nowPlayingMessage":{"enabled":false}}""");

		Assert.Equal("""{"enabled":false}""", await Section(response, "nowPlayingMessage"));
		first.Dispose();
		using var ownerAfterRestart = await PairOwner(StartServer());
		Assert.Equal("""{"enabled":false}""", await Section(await ownerAfterRestart.GetAsync("/api/v1/server/settings",
			TestContext.Current.CancellationToken), "nowPlayingMessage"));
	}

	[Theory]
	[InlineData("""{"nowPlayingMessage":{}}""")]
	[InlineData("""{"nowPlayingMessage":false}""")]
	public async Task MalformedNowPlayingMessageIsRefused(string change)
	{
		using var owner = await PairOwner(StartServer());

		using var response = await Put(owner, change);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	public async Task LanguageIsEnglishUntilAnOwnerChoosesGerman()
	{
		var first = StartServer();
		using var owner = await PairOwner(first);
		Assert.Equal("""{"code":"en"}""", await Section(await owner.GetAsync("/api/v1/server/settings",
			TestContext.Current.CancellationToken), "language"));

		using var response = await Put(owner, """{"language":{"code":"de"}}""");

		Assert.Equal("""{"code":"de"}""", await Section(response, "language"));
		first.Dispose();
		using var ownerAfterRestart = await PairOwner(StartServer());
		Assert.Equal("""{"code":"de"}""", await Section(await ownerAfterRestart.GetAsync("/api/v1/server/settings",
			TestContext.Current.CancellationToken), "language"));
	}

	[Theory]
	[InlineData("""{"language":{}}""")]
	[InlineData("""{"language":"de"}""")]
	[InlineData("""{"language":{"code":"fr"}}""")]
	[InlineData("""{"language":{"code":"DE"}}""")]
	[InlineData("""{"language":{"code":1}}""")]
	[InlineData("""{"language":{"code":null}}""")]
	public async Task MalformedLanguageIsRefused(string change)
	{
		using var owner = await PairOwner(StartServer());

		using var response = await Put(owner, change);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Equal("""{"code":"en"}""", await Section(await owner.GetAsync("/api/v1/server/settings",
			TestContext.Current.CancellationToken), "language"));
	}

	private static async Task<string> Playlists(HttpClient client)
	{
		using var response = await client.GetAsync("/api/v1/server/settings", TestContext.Current.CancellationToken);
		return await Section(response, "playlists");
	}

	private static async Task<string> Section(HttpResponseMessage response, string name)
	{
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using var settings = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
		return settings.RootElement.GetProperty(name).GetRawText();
	}

	private static async Task<string> NetworkAccess(HttpClient client)
	{
		using var response = await client.GetAsync("/api/v1/server/settings", TestContext.Current.CancellationToken);
		return await NetworkAccess(response);
	}

	private static async Task<string> NetworkAccess(HttpResponseMessage response)
	{
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using var settings = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
		return settings.RootElement.GetProperty("networkAccess").GetRawText();
	}

	private static async Task<string?> Detail(HttpResponseMessage response)
	{
		using var problem = JsonDocument.Parse(await response.Text());
		return problem.RootElement.GetProperty("detail").GetString();
	}

	private static Task<HttpResponseMessage> Put(HttpClient client, string body) =>
		client.PutAsync("/api/v1/server/settings",
			new StringContent(body, Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken);
}
