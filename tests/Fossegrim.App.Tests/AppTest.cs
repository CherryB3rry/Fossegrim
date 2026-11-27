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

	private protected async Task<TestApp> StartApp(bool privateFileFallback = true) =>
		Started(await TestApp.Start(AppDirectory, KeyStore, privateFileFallback, Clock));

	private protected T Started<T>(T thing) where T : IAsyncDisposable
	{
		started.Add(thing);
		return thing;
	}

	/// <summary>Pairs the app and closes it again, so that it loads the bots when it is started next.</summary>
	private protected async Task PairAndClose(string link)
	{
		await using var app = await TestApp.Start(AppDirectory, KeyStore);
		app.Read(() => app.Pairing.Link = link);
		await app.Do(() => app.Pairing.PairWithLinkCommand.ExecuteAsync(null));
		Assert.IsType<Bots.BotListViewModel>(app.Read(() => app.Main.Page));
	}

	/// <summary>The token of the only device the app paired.</summary>
	private protected string Token => Assert.Single(KeyStore.Secrets).Value;

	public async ValueTask DisposeAsync()
	{
		for (var i = started.Count - 1; i >= 0; i--)
			await started[i].DisposeAsync();
		directory.Dispose();
		GC.SuppressFinalize(this);
	}
}
