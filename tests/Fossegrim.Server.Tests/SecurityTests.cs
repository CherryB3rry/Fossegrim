using System.Net.Http.Json;
using System.Xml.Linq;
using Fossegrim.Core.Devices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Fossegrim.Server.Tests;

public sealed class SecurityTests : ServerTest
{
	[Theory]
	[InlineData("https://example.org")]
	[InlineData("http://localhost:3000")]
	[InlineData("http://localhost")]
	[InlineData("null")]
	public async Task CorsHeadersAreAbsent(string origin)
	{
		var server = StartServer();

		using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/v1/pairing");
		preflight.Headers.Add("Access-Control-Request-Method", "POST");
		preflight.Headers.Add("Access-Control-Request-Headers", "content-type");
		await AssertNoCors(server.CreateClient(), preflight);

		using var pairing = new HttpRequestMessage(HttpMethod.Post, "/api/v1/pairing");
		pairing.Content = JsonContent.Create(new { code = server.PrintedCode(), deviceName = "Test PC" });
		var token = await AssertNoCors(server.CreateClient(), pairing);
		Assert.True(token.IsSuccessStatusCode);

		foreach (var path in new[] { "/api/v1/status", "/api/v1/bots", "/hubs/events" })
		{
			using var request = new HttpRequestMessage(HttpMethod.Get, path);
			await AssertNoCors(server.CreateClient(), request);
		}

		using var authenticated = new HttpRequestMessage(HttpMethod.Get, "/api/v1/status");
		var body = await token.Content.ReadFromJsonAsync<Contracts.PairingResponse>(TestContext.Current.CancellationToken);
		await AssertNoCors(server.CreateClientWithToken(body!.Token), authenticated);

		async Task<HttpResponseMessage> AssertNoCors(HttpClient client, HttpRequestMessage request)
		{
			request.Headers.Add("Origin", origin);
			var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
			Assert.DoesNotContain(response.Headers, header => header.Key.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase));
			return response;
		}
	}

	[Fact]
	public void OnlyStatusAndPairingAllowAnonymousAccess()
	{
		var endpoints = StartServer().Services.GetRequiredService<EndpointDataSource>().Endpoints;

		var anonymous = endpoints
			.Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
			.Select(endpoint => ((RouteEndpoint)endpoint).RoutePattern.RawText);

		Assert.Equal(["/api/v1/pairing", "/api/v1/status"], anonymous.Order());
	}

	[Theory]
	[InlineData("Fossegrim.Core")]
	[InlineData("Fossegrim.Contracts")]
	public void ProjectReferencesNothing(string project)
	{
		var file = XDocument.Load(Path.Combine(RepositoryRoot(), "src", project, $"{project}.csproj"));

		Assert.Equal("Microsoft.NET.Sdk", file.Root?.Attribute("Sdk")?.Value);
		Assert.DoesNotContain(file.Descendants(), element => element.Name.LocalName.EndsWith("Reference", StringComparison.Ordinal));
	}

	[Fact]
	public void CoreStartsNoProcesses()
	{
		var references = typeof(PairingService).Assembly.GetReferencedAssemblies().Select(reference => reference.Name);

		Assert.DoesNotContain("System.Diagnostics.Process", references);
	}

	[Fact]
	public void CoreDoesNotKnowHowEventsAreSent()
	{
		var references = typeof(PairingService).Assembly.GetReferencedAssemblies().Select(reference => reference.Name);

		Assert.DoesNotContain(references, name => name!.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
	}

	private static string RepositoryRoot()
	{
		var directory = new DirectoryInfo(AppContext.BaseDirectory);
		while (!File.Exists(Path.Combine(directory!.FullName, "Fossegrim.slnx")))
			directory = directory.Parent;
		return directory.FullName;
	}
}
