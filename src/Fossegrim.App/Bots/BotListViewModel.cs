using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fossegrim.App.Connection;
using Fossegrim.App.Pairing;
using Fossegrim.App.Texts;
using Fossegrim.Contracts;

namespace Fossegrim.App.Bots;

/// <summary>
/// The bots of the paired server with their connection state. Loads the state once on every connection to the server
/// and follows the events in between. Lives on the UI thread.
/// </summary>
internal sealed partial class BotListViewModel : ObservableObject, IEventClient, IAsyncDisposable
{
	private readonly AppEnvironment environment;
	private readonly Action pairAgain;
	private readonly CertificatePin pin;
	private readonly ServerApi api;
	private readonly EventStream events;
	private readonly CancellationTokenSource stop = new();
	private Task running = Task.CompletedTask;

	public BotListViewModel(PairedServer server, AppEnvironment environment, Action pairAgain)
	{
		this.environment = environment;
		this.pairAgain = pairAgain;
		pin = new CertificatePin(server.Server.Pin);
		api = new ServerApi(server.Server, pin, server.Token);
		events = new EventStream(server, pin, this, environment.Ui, environment.ReconnectDelay);
		Notifications = new NotificationList(environment.Time, environment.Ui);
		Bots.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
		events.Reconnecting += () => State = LinkState.Reconnecting;
		events.Reconnected += () => running = Load();
		events.Closed += () =>
		{
			if (pin.Refused)
				State = LinkState.CertificateRefused;
		};
	}

	public ObservableCollection<BotViewModel> Bots { get; } = [];

	public NotificationList Notifications { get; }

	/// <summary>Whether the server has no bot, once its bots are loaded.</summary>
	public bool IsEmpty => State == LinkState.Live && Bots.Count == 0;

	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(StateText), nameof(CanPairAgain), nameof(IsEmpty))]
	public partial LinkState State { get; private set; }

	public string StateText => State switch
	{
		LinkState.Connecting => AppTexts.LinkConnecting,
		LinkState.Live => AppTexts.LinkLive,
		LinkState.Reconnecting => AppTexts.LinkReconnecting,
		_ => AppTexts.LinkCertificateRefused,
	};

	public bool CanPairAgain => State == LinkState.CertificateRefused;

	/// <summary>Connects to the server in the background.</summary>
	public void Start() => running = Run();

	[RelayCommand]
	private void PairAgain() => pairAgain();

	public async ValueTask DisposeAsync()
	{
		await stop.CancelAsync();
		await running.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		await events.DisposeAsync();
		foreach (var bot in Bots)
			bot.Playback.Dispose();
		Notifications.Dispose();
		api.Dispose();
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
		await Load();
	}

	/// <summary>
	/// Joins every bot and loads its state once. Joined first, so that no event between loading and joining is missed.
	/// </summary>
	private async Task Load()
	{
		for (var attempt = 0; !stop.IsCancellationRequested; attempt++)
		{
			try
			{
				var bots = await api.Bots(stop.Token);
				foreach (var gone in Bots.Where(shown => bots.All(bot => bot.Id != shown.Id)).ToList())
				{
					Bots.Remove(gone);
					gone.Playback.Dispose();
				}
				foreach (var summary in bots)
				{
					var bot = Bots.FirstOrDefault(shown => shown.Id == summary.Id);
					if (bot is null)
						Bots.Add(bot = new BotViewModel(summary.Id)
						{
							Playback = new PlaybackViewModel(summary.Id, api, environment.Time, environment.Ui),
						});
					bot.ForgetVersions();
					await events.JoinBot(bot.Id, stop.Token);
					bot.Apply(await api.State(bot.Id, stop.Token));
				}
				State = LinkState.Live;
				return;
			}
			catch (Exception) when (pin.Refused)
			{
				State = LinkState.CertificateRefused;
				return;
			}
			catch (OperationCanceledException) when (stop.IsCancellationRequested)
			{
				return;
			}
			catch (Exception e) when (e is HttpRequestException or ServerProblemException or TaskCanceledException
				or InvalidOperationException or Microsoft.AspNetCore.SignalR.HubException)
			{
				// The connection to the server broke off again; the events tell when it is back.
				if (State == LinkState.Reconnecting)
					return;
				await Task.Delay(environment.ReconnectDelay(attempt), stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			}
		}
	}

	public Task BotStateChanged(BotStateChanged change)
	{
		Bots.FirstOrDefault(bot => bot.Id == change.BotId)?.Apply(change);
		return Task.CompletedTask;
	}

	public Task QueueChanged(QueueChanged change)
	{
		Bots.FirstOrDefault(bot => bot.Id == change.BotId)?.Playback.Apply(change);
		return Task.CompletedTask;
	}

	public Task NowPlayingChanged(NowPlayingChanged change)
	{
		Bots.FirstOrDefault(bot => bot.Id == change.BotId)?.Playback.Apply(change);
		return Task.CompletedTask;
	}

	public Task PlayerPositionChanged(PlayerPositionChanged change)
	{
		Bots.FirstOrDefault(bot => bot.Id == change.BotId)?.Playback.Apply(change);
		return Task.CompletedTask;
	}

	public Task SettingsChanged(BotSettingsChanged change) => Task.CompletedTask;

	public Task DevicesChanged(DevicesChanged change) => Task.CompletedTask;

	public Task Notification(Notification notification)
	{
		Notifications.Show(notification, Bots.FirstOrDefault(bot => bot.Id == notification.BotId)?.Nickname);
		return Task.CompletedTask;
	}
}
