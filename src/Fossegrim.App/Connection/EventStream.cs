using Fossegrim.App.Pairing;
using Fossegrim.Contracts;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Fossegrim.App.Connection;

/// <summary>
/// The events of one server over SignalR. They reach the sink on the UI thread, in the order the server sent them.
/// The connection is not made again on its own: its owner is told when it is gone and starts it again, by the clock
/// it was given, but never to a server with another certificate or one that refused the token.
/// </summary>
internal sealed class EventStream : IAsyncDisposable
{
	private const string Path = "hubs/events";

	private readonly HubConnection connection;
	private readonly CertificatePin pin;
	private readonly Func<int, TimeSpan> delay;
	private readonly TimeProvider time;

	/// <param name="delay">How long to wait before the given attempt to connect again, counted from 0.</param>
	/// <param name="time">The clock by which it waits.</param>
	public EventStream(PairedServer server, CertificatePin pin, IEventClient sink, IUiThread ui, Func<int, TimeSpan> delay,
		TimeProvider time)
	{
		this.pin = pin;
		this.delay = delay;
		this.time = time;
		var loopback = ServerEndpoint.IsLoopback(server.Server.Host);
		connection = new HubConnectionBuilder()
			.WithUrl(new Uri(server.Server.BaseAddress, Path), options =>
			{
				// Only WebSockets, so that every connection is one the pin checks below.
				options.Transports = HttpTransportType.WebSockets;
				options.SkipNegotiation = true;
				options.WebSocketFactory = (context, cancellationToken) => Connect(context.Uri, server.Token, loopback, cancellationToken);
			})
			.Build();

		On<BotStateChanged>(nameof(IEventClient.BotStateChanged), sink.BotStateChanged);
		On<QueueChanged>(nameof(IEventClient.QueueChanged), sink.QueueChanged);
		On<NowPlayingChanged>(nameof(IEventClient.NowPlayingChanged), sink.NowPlayingChanged);
		On<PlayerPositionChanged>(nameof(IEventClient.PlayerPositionChanged), sink.PlayerPositionChanged);
		On<BotSettingsChanged>(nameof(IEventClient.SettingsChanged), sink.SettingsChanged);
		On<DevicesChanged>(nameof(IEventClient.DevicesChanged), sink.DevicesChanged);
		On<Notification>(nameof(IEventClient.Notification), sink.Notification);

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

	/// <summary>
	/// The connection is gone: it was lost or closed by the server, or the server presented another certificate or
	/// refused the token. Once it is started again, joined bots have to be joined again and their state loaded again.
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
			catch (TokenRefusedException)
			{
				throw;
			}
			catch (Exception e) when (tokenRefused)
			{
				throw new TokenRefusedException(e);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception)
			{
				// Whatever else broke the start is tried again, or the link would stay unconnected for good. A server that
				// is just stopping can close the connection before the handshake, which SignalR throws as an
				// InvalidOperationException; a handshake that times out is an OperationCanceledException.
				await Task.Delay(delay(attempt), time, cancellationToken);
			}
		}
	}

	/// <summary>Whether the connection is open; when it is not, <see cref="Closed"/> has come or comes soon.</summary>
	public bool IsConnected => connection.State == HubConnectionState.Connected;

	public Task JoinBot(Guid bot, CancellationToken cancellationToken) =>
		connection.InvokeAsync(nameof(IEventHub.JoinBot), bot, cancellationToken);

	public ValueTask DisposeAsync() => connection.DisposeAsync();
}

/// <summary>The server refused the token: this device is no longer paired with it, for example because it was revoked.</summary>
internal sealed class TokenRefusedException(Exception? inner = null)
	: Exception("The server refused the token of this device.", inner);

/// <summary>The server presented another certificate than the one pinned when pairing. Nothing was sent to it.</summary>
internal sealed class CertificateRefusedException() : Exception("The server presented another certificate than when paired.");
