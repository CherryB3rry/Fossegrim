using Fossegrim.App.Pairing;
using Fossegrim.Contracts;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Fossegrim.App.Connection;

/// <summary>
/// The events of one server over SignalR. They reach the sink on the UI thread, in the order the server sent them.
/// A lost connection is made again and again, but never to a server with another certificate.
/// </summary>
internal sealed class EventStream : IAsyncDisposable
{
	private const string Path = "hubs/events";

	private readonly HubConnection connection;
	private readonly CertificatePin pin;
	private readonly Func<int, TimeSpan> delay;

	public EventStream(PairedServer server, CertificatePin pin, IEventClient sink, IUiThread ui, Func<int, TimeSpan> delay)
	{
		this.pin = pin;
		this.delay = delay;
		var loopback = ServerEndpoint.IsLoopback(server.Server.Host);
		connection = new HubConnectionBuilder()
			.WithUrl(new Uri(server.Server.BaseAddress, Path), options =>
			{
				// Only WebSockets, so that every connection is one the pin checks below.
				options.Transports = HttpTransportType.WebSockets;
				options.SkipNegotiation = true;
				options.AccessTokenProvider = () => Task.FromResult<string?>(server.Token);
				options.HttpMessageHandlerFactory = _ => ServerTransport.CreateHandler(server.Server, pin);
				options.WebSocketConfiguration = socket =>
				{
					socket.RemoteCertificateValidationCallback = pin.Callback;
					if (loopback)
						socket.Proxy = null;
				};
			})
			.WithAutomaticReconnect(new RetryPolicy(this))
			.Build();

		On<BotStateChanged>(nameof(IEventClient.BotStateChanged), sink.BotStateChanged);
		On<QueueChanged>(nameof(IEventClient.QueueChanged), sink.QueueChanged);
		On<NowPlayingChanged>(nameof(IEventClient.NowPlayingChanged), sink.NowPlayingChanged);
		On<PlayerPositionChanged>(nameof(IEventClient.PlayerPositionChanged), sink.PlayerPositionChanged);
		On<BotSettingsChanged>(nameof(IEventClient.SettingsChanged), sink.SettingsChanged);
		On<DevicesChanged>(nameof(IEventClient.DevicesChanged), sink.DevicesChanged);
		On<Notification>(nameof(IEventClient.Notification), sink.Notification);

		connection.Reconnecting += _ => Post(Reconnecting);
		connection.Reconnected += _ => Post(Reconnected);
		connection.Closed += _ => Post(Closed);

		void On<T>(string name, Func<T, Task> handle) =>
			connection.On<T>(name, change => ui.Post(() => _ = handle(change)));

		Task Post(Action? handler)
		{
			if (handler is not null)
				ui.Post(handler);
			return Task.CompletedTask;
		}
	}

	/// <summary>The connection was lost; it is being made again.</summary>
	public event Action? Reconnecting;

	/// <summary>The connection is back. Joined bots have to be joined again, and their state loaded again.</summary>
	public event Action? Reconnected;

	/// <summary>The connection is gone for good, because the server presented another certificate.</summary>
	public event Action? Closed;

	/// <summary>Connects, and tries again until it works or the certificate is refused.</summary>
	/// <exception cref="CertificateRefusedException"/>
	public async Task StartAsync(CancellationToken cancellationToken)
	{
		for (var attempt = 0; ; attempt++)
		{
			try
			{
				await connection.StartAsync(cancellationToken);
				return;
			}
			catch (Exception) when (pin.Refused)
			{
				throw new CertificateRefusedException();
			}
			catch (Exception e) when (e is HttpRequestException or System.Net.WebSockets.WebSocketException or IOException
				or TimeoutException)
			{
				await Task.Delay(delay(attempt), cancellationToken);
			}
		}
	}

	public Task JoinBot(Guid bot, CancellationToken cancellationToken) =>
		connection.InvokeAsync(nameof(IEventHub.JoinBot), bot, cancellationToken);

	public ValueTask DisposeAsync() => connection.DisposeAsync();

	private sealed class RetryPolicy(EventStream stream) : IRetryPolicy
	{
		public TimeSpan? NextRetryDelay(RetryContext retryContext) =>
			stream.pin.Refused ? null : stream.delay((int)retryContext.PreviousRetryCount);
	}
}

/// <summary>The server presented another certificate than the one pinned when pairing. Nothing was sent to it.</summary>
internal sealed class CertificateRefusedException() : Exception("The server presented another certificate than when paired.");
