using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fossegrim.App.Bots;
using Fossegrim.App.Pairing;
using Fossegrim.App.Secrets;
using Fossegrim.App.Texts;

namespace Fossegrim.App;

/// <summary>The window of the app: pairing until this device is paired, then the bots of the server.</summary>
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

	[RelayCommand]
	private void DismissNotice() => Notice = null;

	public async Task StartAsync()
	{
		if (await Task.Run(servers.Load) is { } server)
			ShowBots(server);
		else
			ShowPairing();
	}

	public async ValueTask DisposeAsync()
	{
		if (Page is IAsyncDisposable page)
			await page.DisposeAsync();
	}

	private async Task PairAgain(BotListViewModel bots)
	{
		await bots.DisposeAsync();
		ShowPairing();
	}

	private void ShowPairing() => Page = new PairingViewModel(new Pairer(environment.DeviceName), Paired);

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
		ShowBots(server);
	}

	private void ShowBots(PairedServer server)
	{
		BotListViewModel? bots = null;
		bots = new BotListViewModel(server, environment, () => _ = PairAgain(bots!));
		Page = bots;
		bots.Start();
	}
}
