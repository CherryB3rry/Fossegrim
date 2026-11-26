using System.Net;

namespace Fossegrim.Server.Tests;

public sealed class AuthenticationTests : ServerTest
{
	[Fact]
	public async Task StatusNeedsNoToken()
	{
		var server = StartServer();
		using var client = server.CreateClient();

		var response = await client.GetAsync("/api/v1/status", TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Theory]
	[InlineData("GET", "/")]
	[InlineData("GET", "/api/v1/bots")]
	[InlineData("DELETE", "/api/v1/status")]
	[InlineData("GET", "/api/v1/pairing")]
	[InlineData("POST", "/api/v1/pairing-codes")]
	[InlineData("GET", "/api/v1/devices")]
	[InlineData("DELETE", "/api/v1/devices/00000000-0000-0000-0000-000000000001")]
	[InlineData("POST", "/hubs/events/negotiate?negotiateVersion=1")]
	[InlineData("GET", "/hubs/events")]
	public async Task EverythingElseAnswers401WithoutToken(string method, string path)
	{
		var server = StartServer();
		using var client = server.CreateClient();

		using var request = new HttpRequestMessage(new HttpMethod(method), path);
		var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
	}

	[Theory]
	[InlineData("Bearer")]
	[InlineData("Bearer ")]
	[InlineData("Bearer wrong-token")]
	[InlineData("Bearer AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
	[InlineData("Basic dXNlcjpwYXNzd29yZA==")]
	public async Task InvalidCredentialsAnswer401(string header)
	{
		var server = StartServer();
		await server.Pair(server.PrintedCode());
		using var client = server.CreateClient();
		client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", header);

		var response = await client.GetAsync("/api/v1/bots", TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
		Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
	}

	[Fact]
	public async Task StoredHashIsNotAToken()
	{
		var server = StartServer();
		var pairing = await server.Pair(server.PrintedCode());
		var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(pairing.Token)));

		Assert.False(await server.Accepts(hash));
	}
}
