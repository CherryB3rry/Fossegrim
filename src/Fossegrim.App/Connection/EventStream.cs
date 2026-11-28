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
				options.WebSocketFactory = (context, cancellationToken) => Connect(context.Uri, server.Token, loopback, cancellationToken);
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

	/// <summary>
	/// The connection is gone: the server presented another certificate or refused the token, or it closed the
	/// connection, which is not made again on its own then.
	/// </summary>
	public event Action? Closed;

	private volatile bool tokenRefused;

	/// <summary>Whether the server refused the token, because this device is no longer paired with it.</summary>
	public bool TokenRefused => tokenRefused;

	/// <summary>
	/// Opens the WebSocket, as the client of SignalR would, but tells a refused token from a lost connection: a revoked
	/// device is not let in again, however often it tries.
	/// </summary>
	private async ValueTask<System.Net.WebSockets.WebSocket> Connect(Uri address, string token, bool loopback,
		CancellationToken cancellationToken)
	{
		var socket = new System.Net.WebSockets.ClientWebSocket();
		socket.Options.SetRequestHeader("Authorization", $"Bearer {token}");
		socket.Options.RemoteCertificateValidationCallback = pin.Callback;
		socket.Options.CollectHttpResponseDetails = true;
		if (loopback)
			socket.Options.Proxy = null;
		try
		{
			await socket.ConnectAsync(address, cancellationToken);
			return socket;
		}
		catch (System.Net.WebSockets.WebSocketException e) when (socket.HttpStatusCode == System.Net.HttpStatusCode.Unauthorized)
		{
			socket.Dispose();
			tokenRefused = true;
			throw new TokenRefusedException(e);
		}
		catch
		{
			socket.Dispose();
			throw;
		}
	}

	/// <summary>Connects, and tries again until it works or the certificate or the token is refused.</summary>
	/// <exception cref="CertificateRefusedException"/>
	/// <exception cref="TokenRefusedException"/>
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
			catch (Exception e) when (tokenRefused && e is not TokenRefusedException)
			{
				throw new TokenRefusedException(e);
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
			stream.pin.Refused || stream.tokenRefused ? null : stream.delay((int)retryContext.PreviousRetryCount);
	}
}

/// <summary>The server refused the token: this device is no longer paired with it, for example because it was revoked.</summary>
internal sealed class TokenRefusedException(Exception? inner = null)
	: Exception("The server refused the token of this device.", inner);

/// <summary>The server presented another certificate than the one pinned when pairing. Nothing was sent to it.</summary>
internal sealed class CertificateRefusedException() : Exception("The server presented another certificate than when paired.");
