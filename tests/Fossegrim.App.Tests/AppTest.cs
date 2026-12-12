using Fossegrim.Server.Tests;
using Microsoft.Extensions.Time.Testing;

namespace Fossegrim.App.Tests;

/// <summary>Base of tests of the app against real servers. Each test has fresh directories and its own key store.</summary>
public abstract class AppTest : IAsyncDisposable
{
	private readonly TemporaryDirectory directory = new();
	private readonly List<IAsyncDisposable> started = [];

	protected AppTest() => AppDirectory = directory.NewPath("app");

	/// <summary>Where the app keeps its files.</summary>
	protected string AppDirectory { get; }

	private protected MemoryKeyStore KeyStore { get; } = new();

	/// <summary>The clock of the app: it moves only when the test moves it.</summary>
	private protected FakeTimeProvider Clock { get; } = new();

	private protected async Task<RunningServer> StartServer(bool networkAccess = true, string name = "server") =>
		Started(await RunningServer.Start(directory.NewPath(name), networkAccess));

	/// <param name="systemLanguage">The language the system is set to; <c>null</c> for the one of the test run.</param>
	private protected async Task<TestApp> StartApp(bool privateFileFallback = true,
		System.Globalization.CultureInfo? systemLanguage = null) =>
		Started(await TestApp.Start(AppDirectory, KeyStore, Clock, privateFileFallback, systemLanguage: systemLanguage));

	/// <summary>Where the app starts servers on this machine, in this process.</summary>
	private protected InProcessServers LocalServers => localServers ??= Started(new InProcessServers(LocalPort));

	private InProcessServers? localServers;

	private protected FakeAutostart Autostart { get; } = new();

	/// <summary>The data directory of the server that the app runs on this machine.</summary>
	protected string LocalDataDirectory => directory.NewPath("local-server");

	private protected int LocalPort { get; } = FixedPorts.Next();

	/// <summary>The app that brings its own server, as it is downloaded.</summary>
	private protected async Task<TestApp> StartDesktopApp() => Started(await TestApp.Start(AppDirectory, KeyStore, Clock,
		desktop: new Desktop.DesktopEnvironment(LocalDataDirectory, LocalPort, LocalServers, Autostart)));

	private protected T Started<T>(T thing) where T : IAsyncDisposable
	{
		started.Add(thing);
		return thing;
	}

	/// <summary>Pairs the app and closes it again, so that it loads the bots when it is started next.</summary>
	private protected async Task PairAndClose(string link)
	{
		await using var app = await TestApp.Start(AppDirectory, KeyStore, Clock);
		app.Read(() => app.Pairing.Link = link);
		await app.Do(() => app.Pairing.PairWithLinkCommand.ExecuteAsync(null));
		Assert.IsType<Bots.BotListViewModel>(app.Read(() => app.Main.Page));
	}

	/// <summary>The token of the only device the app paired.</summary>
	private protected string Token => Assert.Single(KeyStore.Secrets).Value;

	/// <summary>
	/// The apps are closed first: a server that stops while an app still runs would wait for the app, which connects to
	/// it again at once.
	/// </summary>
	public async ValueTask DisposeAsync()
	{
		var apps = started.OfType<TestApp>().Reverse().ToList();
		foreach (var app in apps)
			await app.DisposeAsync();
		for (var i = started.Count - 1; i >= 0; i--)
			if (started[i] is not TestApp)
				await started[i].DisposeAsync();
		directory.Dispose();
		// The language an app chose is the one of the whole test run.
		Texts.AppTexts.Culture = null;
		GC.SuppressFinalize(this);
	}
}
