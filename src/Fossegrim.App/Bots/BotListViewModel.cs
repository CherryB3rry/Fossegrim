using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fossegrim.App.Connection;
using Fossegrim.App.Pairing;
using Fossegrim.App.Settings;
using Fossegrim.App.Setup;
using Fossegrim.App.Texts;
using Fossegrim.Contracts;

namespace Fossegrim.App.Bots;

/// <summary>
/// The bots of the paired server with their connection state. Loads them once on every connection to the server and
/// follows the events in between. Opens the pages of a bot and of the devices in its place. Lives on the UI thread.
/// </summary>
internal sealed partial class BotListViewModel : ObservableObject, IEventClient, IAsyncDisposable
{
	private readonly AppEnvironment environment;
	private readonly Action pairAgain;
	private readonly ServerLink link;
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
		CanManageBots = server.Role == DeviceRole.Owner;
		thisDevice = server.DeviceId;
		link = new ServerLink(server, environment, this, LoadBots, Loaded, tokenRefused);
		Notifications = new NotificationList(environment.Time, environment.Ui);
		Bots.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
		link.PropertyChanged += (_, change) =>
		{
			if (change.PropertyName == nameof(ServerLink.State))
			{
				if (State != LinkState.Live)
					foreach (var bot in Bots)
						bot.Forget();
				OnPropertyChanged(nameof(State));
				OnPropertyChanged(nameof(StateText));
				OnPropertyChanged(nameof(CanPairAgain));
				OnPropertyChanged(nameof(IsEmpty));
			}
		};
	}

	private ServerApi Api => link.Api;

	/// <summary>Cancelled once the list is closed.</summary>
	private CancellationToken Closing => link.Closing;

	public ObservableCollection<BotViewModel> Bots { get; } = [];

	public NotificationList Notifications { get; }

	/// <summary>Whether the server has no bot, once its bots are loaded.</summary>
	public bool IsEmpty => State == LinkState.Live && Bots.Count == 0;

	public LinkState State => link.State;

	/// <summary>
	/// Whether the server was stopped on purpose, from the app on its machine, and has not been started again. The link
	/// keeps trying, so that it finds the server once it is started some other way.
	/// </summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(StateText))]
	public partial bool ServerStopped { get; set; }

	public string StateText => State switch
	{
		LinkState.Connecting => AppTexts.LinkConnecting,
		LinkState.Live => AppTexts.LinkLive,
		LinkState.Reconnecting when ServerStopped => AppTexts.LinkServerStopped,
		LinkState.Reconnecting => AppTexts.LinkReconnecting,
		LinkState.TokenRefused => AppTexts.LinkTokenRefused,
		_ => AppTexts.LinkCertificateRefused,
	};

	public bool CanPairAgain => State == LinkState.CertificateRefused;

	/// <summary>Connects to the server in the background.</summary>
	public void Start() => link.Start();

	[RelayCommand]
	private void PairAgain() => pairAgain();

	/// <summary>
	/// Whether this device may create bots, change their settings and chat roles, manage devices and change the settings
	/// of the server: only an Owner may.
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
		var wizard = new SetupWizardViewModel(Api, WizardFinished, Closing);
		Dialog = wizard;
		await wizard.StartAsync();
	}

	[RelayCommand]
	private async Task OpenSettings(BotViewModel bot)
	{
		if (!CanManageBots)
			return;
		var settings = new BotSettingsViewModel(Api, bot.Id, () =>
		{
			Dialog = null;
			return Task.CompletedTask;
		}, Closing);
		Dialog = settings;
		await settings.LoadAsync();
	}

	[RelayCommand]
	private async Task OpenRoles(BotViewModel bot)
	{
		if (!CanManageBots)
			return;
		var roles = new ChatRolesViewModel(Api, bot.Id, CloseDialog, Closing);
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
		var devices = new DevicesViewModel(Api, thisDevice, CloseDialog, Closing);
		Dialog = devices;
		await devices.LoadAsync();
	}

	[RelayCommand]
	private async Task OpenServerSettings()
	{
		if (!CanManageBots)
			return;
		var settings = new ServerSettingsViewModel(Api, CloseDialog, Closing);
		Dialog = settings;
		await settings.LoadAsync();
	}

	/// <summary>There is no event for a new bot, so the list is loaded again.</summary>
	private async Task WizardFinished(Guid? created)
	{
		Dialog = null;
		if (created is null)
			return;
		await link.Reload();
	}

	/// <summary>Why the last thing the user asked of a bot was not done; <c>null</c> when it was.</summary>
	[ObservableProperty]
	public partial string? ActionProblem { get; private set; }

	[RelayCommand]
	private Task Connect(BotViewModel bot) => Act(async () => bot.Apply(await Api.Connect(bot.Id, Closing)));

	[RelayCommand]
	private Task Disconnect(BotViewModel bot) => Act(async () => bot.Apply(await Api.Disconnect(bot.Id, Closing)));

	private Task Act(Func<Task> action)
	{
		ActionProblem = null;
		return UserAction.Request(action, problem => ActionProblem = problem, Closing);
	}

	public async ValueTask DisposeAsync()
	{
		await link.DisposeAsync();
		foreach (var bot in Bots)
			bot.Playback.Dispose();
		Notifications.Dispose();
	}

	/// <summary>Joins every bot and loads its state once.</summary>
	private async Task LoadBots(CancellationToken cancellationToken)
	{
		CanManageBots = (await Api.ThisDevice(cancellationToken)).Role == DeviceRole.Owner;
		var bots = await Api.Bots(cancellationToken);
		foreach (var gone in Bots.Where(shown => bots.All(bot => bot.Id != shown.Id)).ToList())
		{
			Bots.Remove(gone);
			gone.Playback.Dispose();
		}
		foreach (var summary in bots)
		{
			var bot = Bot(summary.Id);
			if (bot is null)
				Bots.Add(bot = new BotViewModel(summary.Id)
				{
					Playback = new PlaybackViewModel(summary.Id, Api, environment.Time, environment.Ui),
				});
			bot.ForgetVersions();
			await link.JoinBot(bot.Id, cancellationToken);
			bot.Apply(await Api.State(bot.Id, cancellationToken));
		}
	}

	private async Task Loaded()
	{
		// Changes while the connection was away came without an event.
		if (Dialog is DevicesViewModel devices)
			await devices.LoadAsync();
		OfferWizard();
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
		Bot(change.BotId)?.Apply(change);
		return Task.CompletedTask;
	}

	public Task QueueChanged(QueueChanged change)
	{
		Bot(change.BotId)?.Playback.Apply(change);
		return Task.CompletedTask;
	}

	public Task NowPlayingChanged(NowPlayingChanged change)
	{
		Bot(change.BotId)?.Playback.Apply(change);
		return Task.CompletedTask;
	}

	public Task PlayerPositionChanged(PlayerPositionChanged change)
	{
		Bot(change.BotId)?.Playback.Apply(change);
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
		Notifications.Show(notification, notification.BotId is { } bot ? Bot(bot)?.Nickname : null);
		return Task.CompletedTask;
	}

	/// <summary>The app does not delete bots yet; the bot stays in the list until it is loaded again.</summary>
	public Task BotDeleted(BotDeleted deletion) => Task.CompletedTask;

	private BotViewModel? Bot(Guid id) => Bots.FirstOrDefault(bot => bot.Id == id);
}
