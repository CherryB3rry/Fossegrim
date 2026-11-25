using System.Net;
using Fossegrim.Contracts;

namespace Fossegrim.Server.Tests;

public sealed class PairingTests : ServerTest
{
	[Fact]
	public async Task CodeIsExchangedForWorkingToken()
	{
		var server = StartServer();

		var pairing = await server.Pair(server.PrintedCode());

		Assert.True(await server.Accepts(pairing.Token));
	}

	[Fact]
	public async Task FirstDeviceIsOwner()
	{
		var server = StartServer();

		var pairing = await server.Pair(server.PrintedCode());

		Assert.Equal(DeviceRole.Owner, pairing.Role);
	}

	[Fact]
	public async Task CodeWorksOnlyOnce()
	{
		var server = StartServer();
		var code = server.PrintedCode();
		await server.Pair(code);

		using var second = await server.PostPairing(code);

		Assert.Equal(HttpStatusCode.Forbidden, second.StatusCode);
		Assert.Equal("application/problem+json", second.Content.Headers.ContentType?.MediaType);
	}

	[Fact]
	public async Task CodeWorksUntilItExpires()
	{
		var server = StartServer();
		var code = server.PrintedCode();
		Clock.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));

		using var response = await server.PostPairing(code);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	public async Task CodeExpiresAfter10Minutes()
	{
		var server = StartServer();
		var code = server.PrintedCode();
		Clock.Advance(TimeSpan.FromMinutes(10));

		using var response = await server.PostPairing(code);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
	}

	[Fact]
	public async Task CodeMayBeTypedInLowerCaseAndWithoutDash()
	{
		var server = StartServer();
		var code = server.PrintedCode().Replace("-", "").ToLowerInvariant();

		using var response = await server.PostPairing($" {code} ");

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	public async Task FiveFailuresPausePairingForTheRestOfTheMinute()
	{
		var server = StartServer();
		var code = server.PrintedCode();
		await server.FailPairing(5);

		using var paused = await server.PostPairing(code);
		Assert.Equal(HttpStatusCode.TooManyRequests, paused.StatusCode);
		Assert.Equal("application/problem+json", paused.Content.Headers.ContentType?.MediaType);
		Assert.Equal(TimeSpan.FromSeconds(60), paused.Headers.RetryAfter?.Delta);

		Clock.Advance(TimeSpan.FromSeconds(60));
		using var resumed = await server.PostPairing(code);
		Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
	}

	[Fact]
	public async Task FourFailuresDoNotPausePairing()
	{
		var server = StartServer();
		await server.FailPairing(4);

		using var response = await server.PostPairing(server.PrintedCode());

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	public async Task FailuresSpreadOverMoreThanAMinuteDoNotPausePairing()
	{
		var server = StartServer();
		await server.FailPairing(4);
		Clock.Advance(TimeSpan.FromSeconds(61));
		await server.FailPairing(4);

		using var response = await server.PostPairing(server.PrintedCode());

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	public async Task TenFailuresInvalidateTheCode()
	{
		var server = StartServer();
		var code = server.PrintedCode();
		await server.FailPairing(5);
		Clock.Advance(TimeSpan.FromMinutes(1));
		await server.FailPairing(5);
		Clock.Advance(TimeSpan.FromMinutes(1));

		using var response = await server.PostPairing(code);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
	}

	[Fact]
	public async Task NineFailuresDoNotInvalidateTheCode()
	{
		var server = StartServer();
		var code = server.PrintedCode();
		await server.FailPairing(5);
		Clock.Advance(TimeSpan.FromMinutes(1));
		await server.FailPairing(4);

		using var response = await server.PostPairing(code);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	public async Task FailuresStillCountAfterARestart()
	{
		var first = StartServer();
		await first.Pair(first.PrintedCode());
		var code = await PairCommandCode();
		await first.FailPairing(5);
		first.Dispose();
		Clock.Advance(TimeSpan.FromMinutes(1));
		var second = StartServer();
		await second.FailPairing(5);
		Clock.Advance(TimeSpan.FromMinutes(1));

		using var response = await second.PostPairing(code);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
	}

	[Fact]
	public async Task ParallelRequestsCannotUseACodeTwice()
	{
		var server = StartServer();
		var code = server.PrintedCode();

		var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => server.PostPairing(code)));

		Assert.Single(responses, response => response.IsSuccessStatusCode);
	}

	[Theory]
	[InlineData(null, "Test PC")]
	[InlineData("", "Test PC")]
	[InlineData("ABCD-EFGH", null)]
	[InlineData("ABCD-EFGH", "  ")]
	[InlineData("ABCD-EFGH", "line\nbreak")]
	[InlineData("ABCD-EFGH", "12345678901234567890123456789012345678901234567890123456789012345")]
	public async Task IncompleteRequestIsRejected(string? code, string? deviceName)
	{
		var server = StartServer();

		using var response = await server.PostPairing(code, deviceName);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
	}

	[Fact]
	public async Task IncompleteRequestDoesNotUseUpTheCode()
	{
		var server = StartServer();
		var code = server.PrintedCode();
		using var incomplete = await server.PostPairing(code, deviceName: "");

		using var response = await server.PostPairing(code);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Fact]
	public async Task MalformedBodyIsRejectedWithProblemDetails()
	{
		var server = StartServer();
		using var client = server.CreateClient();
		using var body = new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json");

		using var response = await client.PostAsync("/api/v1/pairing", body, TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
	}

	[Fact]
	public async Task StatusShowsWhetherADeviceIsPaired()
	{
		var server = StartServer();
		Assert.Equal(SetupState.NotPaired, (await server.Status()).Setup);

		await server.Pair(server.PrintedCode());

		Assert.Equal(SetupState.Paired, (await server.Status()).Setup);
	}
}
