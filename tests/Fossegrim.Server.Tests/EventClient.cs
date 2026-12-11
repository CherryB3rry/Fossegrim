using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Channels;
using Fossegrim.Contracts;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Http.Connections.Client;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;

namespace Fossegrim.Server.Tests;

/// <summary>A real SignalR client that is connected to the events of a server.</summary>
internal sealed class EventClient : IAsyncDisposable
{
	public const string Path = "/hubs/events";

	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

	private readonly HubConnection connection;
	private readonly Channel<object> events = Channel.CreateUnbounded<object>();
	private readonly ConcurrentQueue<string> raw = new();
	private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private EventClient(HubConnection connection)
	{
		this.connection = connection;
		connection.Closed += _ =>
		{
			closed.TrySetResult();
			return Task.CompletedTask;
		};
		Receive<BotStateChanged>(nameof(IEventClient.BotStateChanged));
		Receive<QueueChanged>(nameof(IEventClient.QueueChanged));
		Receive<NowPlayingChanged>(nameof(IEventClient.NowPlayingChanged));
		Receive<PlayerPositionChanged>(nameof(IEventClient.PlayerPositionChanged));
		Receive<BotSettingsChanged>(nameof(IEventClient.SettingsChanged));
		Receive<DevicesChanged>(nameof(IEventClient.DevicesChanged));
		Receive<Notification>(nameof(IEventClient.Notification));
		Receive<BotDeleted>(nameof(IEventClient.BotDeleted));
	}

	/// <param name="token">The device token; <c>null</c> for none.</param>
	public static async Task<EventClient> Connect(InMemoryServer server, string? token,
		HttpTransportType transport = HttpTransportType.WebSockets, bool skipNegotiation = false, string query = "")
	{
		var connection = new HubConnectionBuilder()
			.WithUrl(new Uri(server.Server.BaseAddress, Path + query), options =>
			{
				options.Transports = transport;
				options.SkipNegotiation = skipNegotiation;
				options.AccessTokenProvider = () => Task.FromResult(token);
				options.HttpMessageHandlerFactory = _ => server.Server.CreateHandler();
				options.WebSocketFactory = async (context, cancellationToken) =>
					await WebSocketClient(server, token).ConnectAsync(context.Uri, cancellationToken);
			})
			.Build();
		var client = new EventClient(connection);
		try
		{
			await connection.StartAsync(TestContext.Current.CancellationToken);
		}
		catch
		{
			await client.DisposeAsync();
			throw;
		}
		await client.KnownToTheServer();
		return client;
	}

	/// <summary>
	/// Returns once the server knows the connection. The server takes it in only after the handshake, so the start of the
	/// client can complete earlier, and a notification to every connection could miss it. The server handles calls only
	/// once it knows the connection, so one call that comes back is enough. A connection the server closes at once, as
	/// that of a revoked device, is left to the test.
	/// </summary>
	private async Task KnownToTheServer()
	{
		try
		{
			await connection.InvokeAsync(nameof(IEventHub.LeaveBot), Guid.Empty, TestContext.Current.CancellationToken);
		}
		catch (Exception e) when (e is Microsoft.AspNetCore.SignalR.HubException or InvalidOperationException
			or OperationCanceledException && !TestContext.Current.CancellationToken.IsCancellationRequested)
		{
		}
	}

	public Task Join(Guid botId) =>
		connection.InvokeAsync(nameof(IEventHub.JoinBot), botId, TestContext.Current.CancellationToken);

	public Task Leave(Guid botId) =>
		connection.InvokeAsync(nameof(IEventHub.LeaveBot), botId, TestContext.Current.CancellationToken);

	/// <summary>Completes when the server has closed the connection.</summary>
	public Task Closed => closed.Task.WaitAsync(Patience, TestContext.Current.CancellationToken);

	/// <summary>Every event received so far as it came over the wire.</summary>
	public IEnumerable<string> Raw => raw;

	/// <summary>The next event of any kind, which must be a <typeparamref name="T"/>.</summary>
	public async Task<T> Next<T>()
	{
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		patience.CancelAfter(Patience);
		return Assert.IsType<T>(await events.Reader.ReadAsync(patience.Token));
	}

	/// <summary>The next event of type <typeparamref name="T"/>; events of other types before it are skipped.</summary>
	public async Task<T> NextOf<T>()
	{
		using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		patience.CancelAfter(Patience);
		while (true)
			if (await events.Reader.ReadAsync(patience.Token) is T found)
				return found;
	}

	public ValueTask DisposeAsync() => connection.DisposeAsync();

	private void Receive<T>(string name) => connection.On<JsonElement>(name, change =>
	{
		raw.Enqueue(change.GetRawText());
		events.Writer.TryWrite(change.Deserialize<T>(JsonSerializerOptions.Web)!);
	});

	private static WebSocketClient WebSocketClient(InMemoryServer server, string? token)
	{
		var client = server.Server.CreateWebSocketClient();
		if (token is not null)
			client.ConfigureRequest = request =>
				request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token).ToString();
		return client;
	}
}
