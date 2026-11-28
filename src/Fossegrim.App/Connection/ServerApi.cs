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

	/// <param name="query">A YouTube link or a search term.</param>
	public Task<EnqueueResponse> Enqueue(Guid bot, string query, CancellationToken cancellationToken) =>
		Send<EnqueueResponse>(HttpMethod.Post, $"api/v1/bots/{bot}/queue", new EnqueueRequest(query), cancellationToken);

	public Task Remove(Guid bot, Guid item, CancellationToken cancellationToken) =>
		Send(HttpMethod.Delete, $"api/v1/bots/{bot}/queue/{item}", null, cancellationToken);

	/// <summary>Plays the queue, or the current item on where it was paused.</summary>
	public Task Play(Guid bot, CancellationToken cancellationToken) => Player(bot, "play", null, cancellationToken);

	public Task Pause(Guid bot, CancellationToken cancellationToken) => Player(bot, "pause", null, cancellationToken);

	public Task Stop(Guid bot, CancellationToken cancellationToken) => Player(bot, "stop", null, cancellationToken);

	/// <param name="current">The item the app shows playing; nothing is skipped when another one plays by now.</param>
	public Task Skip(Guid bot, Guid current, CancellationToken cancellationToken) =>
		Player(bot, "skip", new SkipRequest(current), cancellationToken);

	public Task Volume(Guid bot, int volume, CancellationToken cancellationToken) =>
		Send(HttpMethod.Put, $"api/v1/bots/{bot}/player/volume", new VolumeRequest(volume), cancellationToken);

	public Task<BotState> Connect(Guid bot, CancellationToken cancellationToken) =>
		Send<BotState>(HttpMethod.Post, $"api/v1/bots/{bot}/connect", null, cancellationToken);

	public Task<BotState> Disconnect(Guid bot, CancellationToken cancellationToken) =>
		Send<BotState>(HttpMethod.Post, $"api/v1/bots/{bot}/disconnect", null, cancellationToken);

	/// <summary>Readable without a token.</summary>
	public Task<StatusResponse> Status(CancellationToken cancellationToken) =>
		Send<StatusResponse>(HttpMethod.Get, "api/v1/status", null, cancellationToken);

	/// <summary>Has the server look for its tools now, and answers once it has.</summary>
	public Task<ToolsStatus> CheckTools(CancellationToken cancellationToken) =>
		Send<ToolsStatus>(HttpMethod.Post, "api/v1/server/tools/check", null, cancellationToken);

	/// <summary>Creates a bot with a new identity.</summary>
	public Task<BotState> CreateBot(BotSettingsRequest settings, CancellationToken cancellationToken) =>
		Send<BotState>(HttpMethod.Post, "api/v1/bots", settings, cancellationToken);

	public Task<BotSettings> Settings(Guid bot, CancellationToken cancellationToken) =>
		Send<BotSettings>(HttpMethod.Get, $"api/v1/bots/{bot}/settings", null, cancellationToken);

	public Task<BotSettings> ChangeSettings(Guid bot, BotSettingsRequest settings, CancellationToken cancellationToken) =>
		Send<BotSettings>(HttpMethod.Put, $"api/v1/bots/{bot}/settings", settings, cancellationToken);

	public Task ImportIdentity(Guid bot, ImportIdentityRequest identity, CancellationToken cancellationToken) =>
		Send(HttpMethod.Put, $"api/v1/bots/{bot}/identity", identity, cancellationToken);

	/// <summary>Ends the server process. Only Owners may.</summary>
	public Task Shutdown(CancellationToken cancellationToken) =>
		Send(HttpMethod.Post, "api/v1/server/shutdown", null, cancellationToken);

	public void Dispose() => client.Dispose();

	private Task Player(Guid bot, string action, object? body, CancellationToken cancellationToken) =>
		Send(HttpMethod.Post, $"api/v1/bots/{bot}/player/{action}", body, cancellationToken);

	private async Task<T> Send<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
	{
		using var response = await SendChecked(method, path, body, cancellationToken);
		return (await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken))!;
	}

	private async Task Send(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
	{
		using var response = await SendChecked(method, path, body, cancellationToken);
	}

	/// <returns>The answer, if it is no error.</returns>
	private async Task<HttpResponseMessage> SendChecked(HttpMethod method, string path, object? body,
		CancellationToken cancellationToken)
	{
		using var request = new HttpRequestMessage(method, path);
		if (body is not null)
			request.Content = JsonContent.Create(body, options: Json);
		var response = await client.SendAsync(request, cancellationToken);
		if (response.IsSuccessStatusCode)
			return response;
		using (response)
			throw await ProblemOf(response, cancellationToken);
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
