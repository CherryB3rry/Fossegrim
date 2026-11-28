using CommunityToolkit.Mvvm.ComponentModel;
using Fossegrim.App.Connection;
using Fossegrim.App.Pairing;
using Fossegrim.Contracts;

namespace Fossegrim.App.Bots;

/// <summary>
/// The connection of the app to the paired server: its events and its API. Everything is loaded once on every
/// connection; a lost connection is made again by the clock of the app, but never to a server with another
/// certificate or one that refused the token. Lives on the UI thread.
/// </summary>
internal sealed partial class ServerLink : ObservableObject, IAsyncDisposable
{
	private readonly AppEnvironment environment;
	private readonly CertificatePin pin;
	private readonly EventStream events;
	private readonly Func<CancellationToken, Task> load;
	private readonly Func<Task> loaded;
	private readonly Action tokenRefused;
	private readonly CancellationTokenSource stop = new();
	private Task running = Task.CompletedTask;

	/// <param name="sink">Gets the events, on the UI thread.</param>
	/// <param name="load">
	/// Joins the bots and loads their state, on every connection. A bot is joined before its state is loaded, so that no
	/// event in between is missed. What it throws because the connection broke off is tried again.
	/// </param>
	/// <param name="loaded">What follows a load, once the link is live.</param>
	/// <param name="tokenRefused">
	/// Called once, on the UI thread, when the server refused the token of this device. The link does nothing more.
	/// </param>
	public ServerLink(PairedServer server, AppEnvironment environment, IEventClient sink,
		Func<CancellationToken, Task> load, Func<Task> loaded, Action tokenRefused)
	{
		this.environment = environment;
		this.load = load;
		this.loaded = loaded;
		this.tokenRefused = tokenRefused;
		pin = new CertificatePin(server.Server.Pin);
		Api = new ServerApi(server.Server, pin, server.Token);
		events = new EventStream(server, pin, sink, environment.Ui, environment.ReconnectDelay, environment.Time);
		events.Closed += () =>
		{
			if (pin.Refused)
				State = LinkState.CertificateRefused;
			else if (events.TokenRefused)
				RefuseToken();
			else if (!stop.IsCancellationRequested)
			{
				// Lost, or closed by the server, for example because this device was revoked. Connecting again tells.
				State = LinkState.Reconnecting;
				running = Run();
			}
		};
	}

	public ServerApi Api { get; }

	/// <summary>Cancelled once the link is closed.</summary>
	public CancellationToken Closing => stop.Token;

	[ObservableProperty]
	public partial LinkState State { get; private set; }

	/// <summary>Connects in the background.</summary>
	public void Start() => running = Run();

	/// <summary>Loads everything again, for a change that came without an event.</summary>
	public Task Reload() => running = Load();

	/// <summary>From now on the events of the bot arrive.</summary>
	public Task JoinBot(Guid bot, CancellationToken cancellationToken) => events.JoinBot(bot, cancellationToken);

	public async ValueTask DisposeAsync()
	{
		await stop.CancelAsync();
		await running.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		await events.DisposeAsync();
		Api.Dispose();
		stop.Dispose();
	}

	private async Task Run()
	{
		try
		{
			await events.StartAsync(stop.Token);
		}
		catch (CertificateRefusedException)
		{
			State = LinkState.CertificateRefused;
			return;
		}
		catch (TokenRefusedException)
		{
			RefuseToken();
			return;
		}
		await Load();
	}

	private async Task Load()
	{
		for (var attempt = 0; !stop.IsCancellationRequested; attempt++)
		{
			try
			{
				await load(stop.Token);
				State = LinkState.Live;
				await loaded();
				return;
			}
			catch (Exception) when (pin.Refused)
			{
				State = LinkState.CertificateRefused;
				return;
			}
			catch (ServerProblemException e) when (e.Status == System.Net.HttpStatusCode.Unauthorized)
			{
				RefuseToken();
				return;
			}
			catch (OperationCanceledException) when (stop.IsCancellationRequested)
			{
				return;
			}
			catch (Exception e) when (e is HttpRequestException or ServerProblemException or TaskCanceledException
				or InvalidOperationException or Microsoft.AspNetCore.SignalR.HubException)
			{
				// Without the connection of the events, connecting again loads everything once it is back.
				if (State == LinkState.Reconnecting || !events.IsConnected)
					return;
				await Task.Delay(environment.ReconnectDelay(attempt), environment.Time, stop.Token)
					.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			}
		}
	}

	/// <summary>
	/// The token is of no use any more, so nothing is tried again. The owner of the link is told after the current work
	/// is done, so that it can close the link.
	/// </summary>
	private void RefuseToken()
	{
		if (State == LinkState.TokenRefused)
			return;
		State = LinkState.TokenRefused;
		environment.Ui.Post(tokenRefused);
	}
}
