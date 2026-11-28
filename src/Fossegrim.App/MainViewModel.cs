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

	public MainViewModel(AppEnvironment environment)
	{
		this.environment = environment;
		var tokens = new TokenStore(environment.KeyStore, Path.Combine(environment.Directory, "device-token.json"),
			environment.PrivateFileFallback);
		servers = new ServerStore(environment.Directory, tokens);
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
		if (environment.Desktop is { } desktop && (server is null || new LocalServer(desktop).Serves(server.Server)))
		{
			Desktop = new DesktopViewModel(new LocalServer(desktop), desktop.Autostart, () => shown, PairWithAnotherServer);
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
		var local = Desktop!.Server;
		try
		{
			await Desktop.EnsureRunning();
			if (!pair)
			{
				local.ForgetOwnerLink();
				return false;
			}
			if (await local.OwnerLink(CancellationToken.None) is not { } link)
			{
				Notice = AppTexts.DesktopNoOwnerLink;
				return false;
			}
			var paired = await new Pairer(environment.DeviceName).Pair(link.Server, link.Code, CancellationToken.None);
			await Paired(paired);
			local.ForgetOwnerLink();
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

	private void ShowPairing()
	{
		shown = null;
		Page = new PairingViewModel(new Pairer(environment.DeviceName), Paired);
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
		bots = new BotListViewModel(server, environment, () => _ = PairAgain(bots!));
		if (Desktop is { } desktop)
		{
			desktop.IsOwner = bots.CanManageBots;
			bots.PropertyChanged += (_, change) =>
			{
				if (change.PropertyName == nameof(BotListViewModel.CanManageBots))
					desktop.IsOwner = bots.CanManageBots;
			};
		}
		Page = bots;
		bots.Start();
	}
}
