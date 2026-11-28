using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Fossegrim.Contracts;

namespace Fossegrim.App.Connection;

/// <summary>The HTTP API of one server, with the types of the contracts.</summary>
internal sealed class ServerApi : IDisposable
{
	private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

	private readonly HttpClient client;

	/// <param name="token">The device token; <c>null</c> before pairing.</param>
	public ServerApi(ServerEndpoint server, CertificatePin pin, string? token)
	{
		client = new HttpClient(ServerTransport.CreateHandler(server, pin))
		{
			BaseAddress = server.BaseAddress,
			Timeout = TimeSpan.FromSeconds(30),
		};
		if (token is not null)
			client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
	}

	public Task<PairingResponse> Pair(string code, string deviceName, CancellationToken cancellationToken) =>
		Send<PairingResponse>(HttpMethod.Post, "api/v1/pairing", new PairingRequest(code, deviceName), cancellationToken);

	public Task<IReadOnlyList<BotSummary>> Bots(CancellationToken cancellationToken) =>
		Send<IReadOnlyList<BotSummary>>(HttpMethod.Get, "api/v1/bots", null, cancellationToken);

	public Task<BotState> State(Guid bot, CancellationToken cancellationToken) =>
		Send<BotState>(HttpMethod.Get, $"api/v1/bots/{bot}/state", null, cancellationToken);

	/// <summary>Ends the server process. Only Owners may.</summary>
	public async Task Shutdown(CancellationToken cancellationToken)
	{
		using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/server/shutdown");
		using var response = await client.SendAsync(request, cancellationToken);
		if (!response.IsSuccessStatusCode)
			throw await ProblemOf(response, cancellationToken);
	}

	public void Dispose() => client.Dispose();

	private async Task<T> Send<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
	{
		using var request = new HttpRequestMessage(method, path);
		if (body is not null)
			request.Content = JsonContent.Create(body, options: Json);
		using var response = await client.SendAsync(request, cancellationToken);
		if (!response.IsSuccessStatusCode)
			throw await ProblemOf(response, cancellationToken);
		return (await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken))!;
	}

	private static async Task<ServerProblemException> ProblemOf(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		string? detail = null;
		try
		{
			using var problem = await JsonDocument.ParseAsync(
				await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
			if (problem.RootElement.TryGetProperty("detail", out var text) && text.ValueKind == JsonValueKind.String)
				detail = text.GetString();
		}
		catch (JsonException)
		{
		}
		var retryAfter = response.Headers.RetryAfter?.Delta;
		return new ServerProblemException(response.StatusCode, detail, retryAfter);
	}
}

/// <summary>The server answered with an error, in the form of Problem Details.</summary>
/// <param name="detail">What the server says went wrong, in English.</param>
internal sealed class ServerProblemException(HttpStatusCode status, string? detail, TimeSpan? retryAfter)
	: Exception(detail ?? $"The server answered {(int)status}.")
{
	public HttpStatusCode Status { get; } = status;

	public string? Detail { get; } = detail;

	public TimeSpan? RetryAfter { get; } = retryAfter;
}
