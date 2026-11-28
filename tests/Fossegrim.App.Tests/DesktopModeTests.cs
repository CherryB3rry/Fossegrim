using Fossegrim.App.Bots;
using Fossegrim.Contracts;

namespace Fossegrim.App.Tests;

/// <summary>The app on the machine of its user, which brings its own server.</summary>
public sealed class DesktopModeTests : AppTest
{
	[Fact]
	public async Task FirstStartStartsTheServerAndPairsByItself()
	{
		var app = await StartDesktopApp();

		Assert.IsType<BotListViewModel>(app.Read(() => app.Main.Page));
		Assert.Equal(1, LocalServers.Starts);
		Assert.Equal(SetupState.Paired, await (await LocalServers.Last).Setup());
		Assert.False(File.Exists(OwnerLinkFile));
	}

	[Fact]
	public async Task ClosingTheAppLeavesTheServerRunning()
	{
		var app = await StartDesktopApp();
		var server = await LocalServers.Last;

		await app.DisposeAsync();

		Assert.False(server.Stopping);
		Assert.Equal(SetupState.Paired, await server.Setup());
	}

	[Fact]
	public async Task NextStartConnectsToTheRunningServer()
	{
		await (await StartDesktopApp()).DisposeAsync();

		var app = await StartDesktopApp();

		Assert.Equal(1, LocalServers.Starts);
		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);
	}

	[Fact]
	public async Task ServerThatRunsAlreadyIsPairedWith()
	{
		LocalServers.Start(LocalDataDirectory);
		await LocalServers.Last;

		var app = await StartDesktopApp();

		Assert.Equal(1, LocalServers.Starts);
		Assert.IsType<BotListViewModel>(app.Read(() => app.Main.Page));
		Assert.False(File.Exists(OwnerLinkFile));
	}

	[Fact]
	public async Task ServerThatWasStoppedIsStartedAgain()
	{
		await (await StartDesktopApp()).DisposeAsync();
		await (await LocalServers.Last).DisposeAsync();

		var app = await StartDesktopApp();

		Assert.Equal(2, LocalServers.Starts);
		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);
		Assert.False(File.Exists(OwnerLinkFile));
		Assert.Single(KeyStore.Secrets);
	}

	[Fact]
	public async Task ServerThatEndsAtOnceIsShownWithItsLogs()
	{
		var app = Started(await TestApp.Start(AppDirectory, KeyStore,
			desktop: new Desktop.DesktopEnvironment(LocalDataDirectory, LocalPort, new EndsAtOnce(), Autostart)));

		Assert.IsType<Pairing.PairingViewModel>(app.Read(() => app.Main.Page));
		var notice = app.Read(() => app.Main.Notice);
		Assert.Contains("1", notice);
		Assert.Contains(Path.Combine(LocalDataDirectory, "logs"), notice);
	}

	[Fact]
	public async Task AppPairedWithAnotherServerStartsNone()
	{
		var remote = await StartServer();
		await PairAndClose(remote.Link);

		var app = await StartDesktopApp();

		Assert.Equal(0, LocalServers.Starts);
		Assert.Null(app.Read(() => app.Main.Desktop));
		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);
	}

	[Fact]
	public async Task StopServerEndsTheServer()
	{
		var app = await StartDesktopApp();
		var server = await LocalServers.Last;

		await app.Do(() => app.Desktop.StopServerCommand.ExecuteAsync(null));

		Assert.True(server.Stopping);
		Assert.False(app.Read(() => app.Desktop.IsRunning));
		Assert.Null(app.Read(() => app.Desktop.Problem));
	}

	[Fact]
	public async Task StoppedServerIsStartedAgainFromTheApp()
	{
		var app = await StartDesktopApp();
		await app.Do(() => app.Desktop.StopServerCommand.ExecuteAsync(null));

		await app.Do(() => app.Desktop.StartServerCommand.ExecuteAsync(null));

		Assert.Equal(2, LocalServers.Starts);
		Assert.True(app.Read(() => app.Desktop.IsRunning));
		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);
		Assert.Single(KeyStore.Secrets);
	}

	private sealed class EndsAtOnce : Desktop.IServerLauncher, Desktop.IStartedServer
	{
		public int? ExitCode => 1;

		public Desktop.IStartedServer Start(string dataDirectory) => this;
	}

	private string OwnerLinkFile => Path.Combine(LocalDataDirectory, "owner-pairing-link");
}
