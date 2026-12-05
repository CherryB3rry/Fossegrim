using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fossegrim.App.Bots;
using Fossegrim.App.Desktop;
using Fossegrim.App.Pairing;
using Fossegrim.App.Secrets;
using Fossegrim.App.Texts;

namespace Fossegrim.App;

/// <summary>
/// The window of the app: pairing until this device is paired, then the bots of the server. An app that brings its own
/// server starts it and pairs with it by itself, unless it is paired with another server.
/// </summary>
internal sealed partial class MainViewModel : ObservableObject, IAsyncDisposable
{
	private readonly AppEnvironment environment;
	private readonly ServerStore servers;
	private readonly LocalSettings settings;

	/// <summary>The settings of the app as they were kept last.</summary>
	private AppSettings kept;

	/// <summary>Whether the chosen language has been loaded; until then a change of it is not saved.</summary>
	private readonly bool languageLoaded;

	public MainViewModel(AppEnvironment environment)
	{
		this.environment = environment;
		var tokens = new TokenStore(environment.KeyStore, Path.Combine(environment.Directory, "device-token.json"),
			environment.PrivateFileFallback);
		servers = new ServerStore(environment.Directory, tokens);
		settings = new LocalSettings(environment.Directory);
		kept = settings.Load();
		// Before the window is shown, so that it shows the chosen language from the start.
		AppLanguage = kept.Language;
		AppLanguages.Apply(AppLanguage, environment.SystemLanguage);
		languageLoaded = true;
	}

	/// <summary>The language of the app. A change applies at once, to what is shown from then on.</summary>
	[ObservableProperty]
	public partial AppLanguage AppLanguage { get; set; }

	public IReadOnlyList<AppLanguage> AppLanguageChoices { get; } = Enum.GetValues<AppLanguage>();

	partial void OnAppLanguageChanged(AppLanguage value)
	{
		AppLanguages.Apply(value, environment.SystemLanguage);
		if (!languageLoaded)
			return;
		try
		{
			Keep(kept with { Language = value });
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			Notice = AppTexts.AppLanguageNotKept;
		}
	}

	/// <summary>The page the window shows.</summary>
	[ObservableProperty]
	public partial ObservableObject? Page { get; private set; }

	/// <summary>Something the user is told once, until it is dismissed.</summary>
	[ObservableProperty]
	public partial string? Notice { get; set; }

	/// <summary>The server the app runs on this machine; <c>null</c> while it is paired with another one.</summary>
	[ObservableProperty]
	public partial DesktopViewModel? Desktop { get; private set; }

	[RelayCommand]
	private void DismissNotice() => Notice = null;

	public async Task StartAsync()
	{
		var server = await Task.Run(servers.Load);
		if (environment.Desktop is { } desktop && (server is null || new LocalServer(desktop, environment.Time).Serves(server.Server)))
		{
			Desktop = new DesktopViewModel(new LocalServer(desktop, environment.Time), desktop.Autostart, () => shown,
				PairWithAnotherServer, kept.StopServerOnClose, stop => Keep(kept with { StopServerOnClose = stop }));
			if (await StartLocalServer(server is null))
				return;
		}
		if (server is not null)
			ShowBots(server);
		else
			ShowPairing();
	}

	/// <summary>Starts the server on this machine and pairs with it, if this device is not paired yet.</summary>
	/// <returns>Whether it paired.</returns>
	private async Task<bool> StartLocalServer(bool pair)
	{
		try
		{
			await Desktop!.EnsureRunning(waitForLink: pair);
			if (!pair)
				return false;
			if (Desktop.TakeOwnerLink() is not { } link)
			{
				Notice = AppTexts.DesktopNoOwnerLink;
				return false;
			}
			var paired = await new Pairer(environment.DeviceName, environment.Time).Pair(link.Server, link.Code, CancellationToken.None);
			await Paired(paired);
			return true;
		}
		catch (LocalServerException e)
		{
			Notice = e.Message;
		}
		catch (PairingException)
		{
			Notice = AppTexts.DesktopNotPaired;
		}
		return false;
	}

	public async ValueTask DisposeAsync()
	{
		if (Page is IAsyncDisposable page)
			await page.DisposeAsync();
	}

	/// <summary>How long the app waits at most for the page to close before it ends.</summary>
	private static readonly TimeSpan ClosePatience = TimeSpan.FromSeconds(5);

	/// <summary>How long the app waits at most for the server on this machine to stop when it closes, as the user wants.</summary>
	private static readonly TimeSpan StopPatience = TimeSpan.FromSeconds(30);

	private Task? closing;
	private bool closed;

	/// <summary>
	/// Whether the app may end now. The first time, it may not: the page is closed in the background, since its work
	/// comes back to the UI thread that asks, and so is the server on this machine when the user wants it stopped with
	/// the app. <paramref name="end"/> is called once that is done, or after a while at most. From then on it may.
	/// </summary>
	public bool MayEnd(Action end)
	{
		if (closed)
			return true;
		closing ??= CloseThenEnd(end);
		return false;
	}

	private async Task CloseThenEnd(Action end)
	{
		try
		{
			await DisposeAsync().AsTask().WaitAsync(ClosePatience, environment.Time);
		}
		catch (Exception)
		{
			// The app ends anyway; the server notices that the connection is gone.
		}
		try
		{
			if (Desktop is { StopsWithApp: true } desktop)
				await desktop.StopWithApp().WaitAsync(StopPatience, environment.Time);
		}
		catch (Exception)
		{
			// The app ends anyway; the server was told to stop, if it could be.
		}
		closed = true;
		end();
	}

	/// <exception cref="IOException"/>
	/// <exception cref="UnauthorizedAccessException"/>
	private void Keep(AppSettings next)
	{
		settings.Save(next);
		kept = next;
	}

	private async Task PairWithAnotherServer()
	{
		if (Page is IAsyncDisposable page)
			await page.DisposeAsync();
		ShowPairing();
	}

	private async Task PairAgain(BotListViewModel bots)
	{
		await bots.DisposeAsync();
		ShowPairing();
	}

	/// <summary>
	/// This device is no longer paired with the server, so the app forgets it. The server on this machine is paired with
	/// again by itself, with the link of its last start, while that is not used yet.
	/// </summary>
	private async Task TokenRefused(BotListViewModel bots, PairedServer server)
	{
		await bots.DisposeAsync();
		try
		{
			await Task.Run(() => servers.Forget(server));
		}
		catch (Exception e) when (e is KeyStoreUnavailableException or IOException or UnauthorizedAccessException)
		{
			// The token is of no use anyway, and is replaced on the next pairing.
		}
		if (Desktop is { } desktop && desktop.Server.Serves(server.Server) && desktop.TakeOwnerLink() is { } link)
		{
			try
			{
				await Paired(await new Pairer(environment.DeviceName, environment.Time).Pair(link.Server, link.Code, CancellationToken.None));
				return;
			}
			catch (PairingException)
			{
			}
		}
		Notice = AppTexts.DeviceNoLongerPaired;
		ShowPairing();
	}

	private void ShowPairing()
	{
		shown = null;
		Page = new PairingViewModel(new Pairer(environment.DeviceName, environment.Time), Paired);
	}

	private async Task Paired(PairedServer server)
	{
		TokenLocation location;
		try
		{
			location = await Task.Run(() => servers.Save(server));
		}
		catch (Exception e) when (e is KeyStoreUnavailableException or IOException or UnauthorizedAccessException)
		{
			throw new PairingException(PairingProblem.TokenNotStored, inner: e);
		}
		if (location.FirstUseOfFile)
			Notice = AppTexts.TokenInPrivateFile;
		if (Desktop is not null && !Desktop.Server.Serves(server.Server))
			Desktop = null;
		ShowBots(server);
	}

	/// <summary>The server whose bots the window shows.</summary>
	private PairedServer? shown;

	private void ShowBots(PairedServer server)
	{
		shown = server;
		BotListViewModel? bots = null;
		bots = new BotListViewModel(server, environment, () => _ = PairAgain(bots!), () => _ = TokenRefused(bots!, server));
		Page = bots;
		if (Desktop is { } desktop)
			Connect(bots, desktop);
		bots.Start();
	}

	/// <summary>Stops the bots page that is no longer shown from following the server on this machine.</summary>
	private Action? unfollowDesktop;

	partial void OnPageChanged(ObservableObject? value)
	{
		unfollowDesktop?.Invoke();
		unfollowDesktop = null;
	}

	/// <summary>
	/// The bots page and the bar of the server on this machine tell each other what they know: whether this device is an
	/// Owner, whether the server answers, and whether it was stopped on purpose.
	/// </summary>
	private void Connect(BotListViewModel bots, DesktopViewModel desktop)
	{
		desktop.IsOwner = bots.CanManageBots;
		bots.ServerStopped = desktop.WasStopped;
		PropertyChangedEventHandler fromBots = (_, change) =>
		{
			if (change.PropertyName == nameof(BotListViewModel.CanManageBots))
				desktop.IsOwner = bots.CanManageBots;
			else if (change.PropertyName == nameof(BotListViewModel.State))
				desktop.Follow(bots.State);
		};
		PropertyChangedEventHandler fromDesktop = (_, change) =>
		{
			if (change.PropertyName == nameof(DesktopViewModel.WasStopped))
				bots.ServerStopped = desktop.WasStopped;
		};
		bots.PropertyChanged += fromBots;
		desktop.PropertyChanged += fromDesktop;
		unfollowDesktop = () =>
		{
			bots.PropertyChanged -= fromBots;
			desktop.PropertyChanged -= fromDesktop;
		};
	}
}
