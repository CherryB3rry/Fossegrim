using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fossegrim.App.Connection;
using Fossegrim.App.Pairing;
using Fossegrim.App.Setup;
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
	private readonly Action tokenRefused;
	private readonly CertificatePin pin;
	private readonly ServerApi api;
	private readonly EventStream events;
	private readonly CancellationTokenSource stop = new();
	private Task running = Task.CompletedTask;
	private bool wizardOffered;
	private readonly Guid thisDevice;

	/// <param name="pairAgain">Shows the pairing, when the user asks for it.</param>
	/// <param name="tokenRefused">
	/// Called once, on the UI thread, when the server refused the token of this device. The list does nothing more.
	/// </param>
	public BotListViewModel(PairedServer server, AppEnvironment environment, Action pairAgain, Action tokenRefused)
	{
		this.environment = environment;
		this.pairAgain = pairAgain;
		this.tokenRefused = tokenRefused;
		CanManageBots = server.Role == DeviceRole.Owner;
		thisDevice = server.DeviceId;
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
			else if (events.TokenRefused)
				RefuseToken();
			else if (!stop.IsCancellationRequested)
			{
				// The server closed the connection, for example because this device was revoked. Connecting again tells.
				State = LinkState.Reconnecting;
				running = Run();
			}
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
		LinkState.TokenRefused => AppTexts.LinkTokenRefused,
		_ => AppTexts.LinkCertificateRefused,
	};

	public bool CanPairAgain => State == LinkState.CertificateRefused;

	/// <summary>Connects to the server in the background.</summary>
	public void Start() => running = Run();

	[RelayCommand]
	private void PairAgain() => pairAgain();

	/// <summary>
	/// Whether this device may create bots, change their settings and chat roles and manage devices: only an Owner may.
	/// The role is asked for on every connection to the server, and a promotion is followed at once.
	/// </summary>
	[ObservableProperty]
	public partial bool CanManageBots { get; private set; }

	/// <summary>The setup wizard or the settings of a bot, shown in place of the list; <c>null</c> for the list.</summary>
	[ObservableProperty]
	public partial ObservableObject? Dialog { get; private set; }

	[RelayCommand]
	private async Task NewBot()
	{
		if (!CanManageBots)
			return;
		var wizard = new SetupWizardViewModel(api, WizardFinished, stop.Token);
		Dialog = wizard;
		await wizard.StartAsync();
	}

	[RelayCommand]
	private async Task OpenSettings(BotViewModel bot)
	{
		if (!CanManageBots)
			return;
		var settings = new BotSettingsViewModel(api, bot.Id, () =>
		{
			Dialog = null;
			return Task.CompletedTask;
		}, stop.Token);
		Dialog = settings;
		await settings.LoadAsync();
	}

	[RelayCommand]
	private async Task OpenRoles(BotViewModel bot)
	{
		if (!CanManageBots)
			return;
		var roles = new ChatRolesViewModel(api, bot.Id, CloseDialog, stop.Token);
		Dialog = roles;
		await roles.LoadAsync();
	}

	private Task CloseDialog()
	{
		Dialog = null;
		return Task.CompletedTask;
	}

	[RelayCommand]
	private async Task OpenDevices()
	{
		if (!CanManageBots)
			return;
		var devices = new DevicesViewModel(api, thisDevice, CloseDialog, stop.Token);
		Dialog = devices;
		await devices.LoadAsync();
	}

	/// <summary>There is no event for a new bot, so the list is loaded again.</summary>
	private async Task WizardFinished(Guid? created)
	{
		Dialog = null;
		if (created is null)
			return;
		running = Load();
		await running;
	}

	/// <summary>Why the last thing the user asked of a bot was not done; <c>null</c> when it was.</summary>
	[ObservableProperty]
	public partial string? ActionProblem { get; private set; }

	[RelayCommand]
	private Task Connect(BotViewModel bot) => Act(async () => bot.Apply(await api.Connect(bot.Id, stop.Token)));

	[RelayCommand]
	private Task Disconnect(BotViewModel bot) => Act(async () => bot.Apply(await api.Disconnect(bot.Id, stop.Token)));

	/// <summary>Does what the user asked; what goes wrong is shown, not thrown.</summary>
	private async Task Act(Func<Task> action)
	{
		ActionProblem = null;
		try
		{
			await action();
		}
		catch (OperationCanceledException) when (stop.IsCancellationRequested)
		{
		}
		catch (Exception e) when (e is HttpRequestException or ServerProblemException or TaskCanceledException)
		{
			ActionProblem = ProblemText(e);
		}
	}

	/// <summary>What to tell the user about a request that failed.</summary>
	internal static string ProblemText(Exception e) => e switch
	{
		ServerProblemException { Status: System.Net.HttpStatusCode.Forbidden } => AppTexts.ActionForbidden,
		ServerProblemException { Detail: { } detail } => string.Format(AppTexts.Culture, AppTexts.ActionRefused, detail),
		_ => AppTexts.ActionUnreachable,
	};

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
		catch (TokenRefusedException)
		{
			RefuseToken();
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
				CanManageBots = (await api.ThisDevice(stop.Token)).Role == DeviceRole.Owner;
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
				// Changes while the connection was away came without an event.
				if (Dialog is DevicesViewModel devices)
					await devices.LoadAsync();
				OfferWizard();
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
				// The connection to the server broke off again; the events tell when it is back.
				if (State == LinkState.Reconnecting)
					return;
				await Task.Delay(environment.ReconnectDelay(attempt), stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			}
		}
	}

	/// <summary>
	/// The token is of no use any more, so nothing is tried again. The owner of the list is told after the current work
	/// is done, so that it can close the list.
	/// </summary>
	private void RefuseToken()
	{
		if (State == LinkState.TokenRefused)
			return;
		State = LinkState.TokenRefused;
		environment.Ui.Post(tokenRefused);
	}

	/// <summary>An Owner whose server has no bot gets the wizard once, without asking for it.</summary>
	private void OfferWizard()
	{
		if (wizardOffered || !CanManageBots || Bots.Count > 0 || Dialog is not null)
			return;
		wizardOffered = true;
		_ = NewBot();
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

	/// <summary>Only Owners hear of it, so this device has just been promoted, if it was not an Owner yet.</summary>
	public Task DevicesChanged(DevicesChanged change)
	{
		CanManageBots = true;
		(Dialog as DevicesViewModel)?.Apply(change.Version, change.Devices);
		return Task.CompletedTask;
	}

	public Task Notification(Notification notification)
	{
		Notifications.Show(notification, Bots.FirstOrDefault(bot => bot.Id == notification.BotId)?.Nickname);
		return Task.CompletedTask;
	}
}
