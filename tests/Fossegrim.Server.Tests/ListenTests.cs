using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;

namespace Fossegrim.Server.Tests;

/// <summary>Runs the server on a real socket, because an in-memory server does not listen at all.</summary>
public sealed class ListenTests : ServerTest
{
	[Theory]
	[InlineData]
	[InlineData("--urls=http://0.0.0.0:0")]
	[InlineData("--urls=http://0.0.0.0:0", "--preferHostingUrls=true")]
	[InlineData("--http_ports=0")]
	[InlineData("--Kestrel:Endpoints:Open:Url=http://0.0.0.0:0")]
	public async Task ListensOnlyOnLoopbackWithPlainHttp(params string[] args)
	{
		await using var app = await StartOnSocket(args);

		var url = new Uri(Assert.Single(app.Urls));
		Assert.Equal("127.0.0.1", url.Host);
		Assert.Equal("http", url.Scheme);
	}

	[Fact]
	public async Task RequestFromLoopbackWithoutTokenIsRejected()
	{
		await using var app = await StartOnSocket();
		using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

		using var response = await client.GetAsync("/api/v1/bots", TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
	}

	[Fact]
	public async Task PrintedLinkContainsTheAddressTheServerListensOn()
	{
		using var output = new StringWriter();
		await using var app = await StartOnSocket([], output);

		Assert.Contains($"fossegrim://{new Uri(app.Urls.Single()).Authority}/pair?code=", output.ToString());
	}

	[Fact]
	public async Task LinkOfALoopbackServerHasNeitherFingerprintNorPublicAddress()
	{
		using var output = new StringWriter();
		await using var app = await StartOnSocket(["--Fossegrim:PublicAddress=bot.example.net"], output);

		var run = await CommandRun.Start(["pair", "--data-dir", DataDirectory, "--public-address", "bot.example.net"], Clock);

		foreach (var text in new[] { output.ToString(), run.Output })
			Assert.Matches(@"fossegrim://127\.0\.0\.1:\d+/pair\?code=[2-9A-Z-]{9}\s", text);
	}

	[Theory]
	[InlineData("127.0.0.1:0")]
	[InlineData("[::1]:0")]
	public async Task EveryLoopbackAddressIsPlainHttp(string listen)
	{
		await using var app = await StartOnSocket($"--Fossegrim:Listen={listen}");

		Assert.Equal("http", new Uri(Assert.Single(app.Urls)).Scheme);
	}

	[Fact]
	public async Task PairCommandPrintsTheAddressOfTheRunningServer()
	{
		await using var app = await StartOnSocket();

		var run = await CommandRun.Start(["pair", "--data-dir", DataDirectory], Clock);

		Assert.Contains($"fossegrim://{new Uri(app.Urls.Single()).Authority}/pair?code=", run.Output);
	}

	[Theory]
	[InlineData("not-an-address")]
	[InlineData("bot.example.net:5443")]
	// IPAddress would read a number as an IPv4 address.
	[InlineData("5443")]
	[InlineData("5443:5443")]
	// Reserved for documentation, so no machine has it.
	[InlineData("192.0.2.1:5443")]
	public async Task AddressesTheServerCannotListenOnAreRefused(string address)
	{
		var run = await CommandRun.Start(["--data-dir", DataDirectory, "--listen", address], Clock);

		Assert.Equal(1, run.ExitCode);
		Assert.Contains(address, run.Error);
	}

	private Task<WebApplication> StartOnSocket(params string[] args) => StartOnSocket(args, TextWriter.Null);

	private async Task<WebApplication> StartOnSocket(string[] args, TextWriter output)
	{
		var app = ServerProgram.CreateApp(
			[$"--Fossegrim:DataDir={DataDirectory}", "--Fossegrim:Listen=127.0.0.1:0", .. args], output);
		ServerProgram.Prepare(app);
		await app.StartAsync(TestContext.Current.CancellationToken);
		return app;
	}
}
