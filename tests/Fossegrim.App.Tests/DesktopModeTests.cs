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
	public async Task LinkThatDoesNotPairIsDeletedAnyway()
	{
		LocalServers.Start(LocalDataDirectory);
		await LocalServers.Last;
		File.WriteAllText(OwnerLinkFile, $"fossegrim://127.0.0.1:{LocalPort}/pair?code=WRONG-CODE");

		var app = await StartDesktopApp();

		Assert.IsType<Pairing.PairingViewModel>(app.Read(() => app.Main.Page));
		Assert.NotNull(app.Read(() => app.Main.Notice));
		Assert.False(File.Exists(OwnerLinkFile));
	}

	[Fact]
	public async Task PairedAppDeletesTheLinkOfAServerStartedAtLogin()
	{
		await (await StartDesktopApp()).DisposeAsync();
		await (await LocalServers.Last).DisposeAsync();
		LocalServers.Start(LocalDataDirectory);
		await LocalServers.Last;
		Assert.True(File.Exists(OwnerLinkFile));

		var app = await StartDesktopApp();

		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);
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
		var app = Started(await TestApp.Start(AppDirectory, KeyStore, Clock,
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
	public async Task OwnerMayStopTheServer()
	{
		var app = await StartDesktopApp();

		await app.Shows(() => app.Desktop.CanStopServer, can => can);
	}

	[Fact]
	public async Task OperatorIsNotOfferedToStopTheServer()
	{
		LocalServers.Start(LocalDataDirectory);
		var server = await LocalServers.Last;
		var owner = await server.PairWithoutApp();
		await PairAndClose(await server.OperatorLink(owner));

		var app = await StartDesktopApp();

		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);
		Assert.True(app.Read(() => app.Desktop.IsRunning));
		Assert.False(app.Read(() => app.Desktop.CanStopServer));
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

	[Fact]
	public async Task SwitchTurnsTheStartAtLoginOnAndOff()
	{
		var app = await StartDesktopApp();
		Assert.False(app.Read(() => app.Desktop.StartsAtLogin));

		app.Read(() => app.Desktop.StartsAtLogin = true);
		await app.Shows(() => Autostart.IsOn, on => on);

		app.Read(() => app.Desktop.StartsAtLogin = false);
		await app.Shows(() => Autostart.IsOn, on => !on);
	}

	[Fact]
	public async Task SwitchShowsWhatTheOperatingSystemHas()
	{
		Autostart.TurnOn();

		var app = await StartDesktopApp();

		Assert.True(app.Read(() => app.Desktop.StartsAtLogin));
	}

	[Fact]
	public async Task StartAtLoginThatCannotBeChangedIsShown()
	{
		var app = await StartDesktopApp();
		Autostart.Broken = true;

		app.Read(() => app.Desktop.StartsAtLogin = true);

		var problem = await app.Shows(() => app.Desktop.Problem, text => text is not null);
		Assert.Contains("systemctl failed", problem);
		Assert.False(app.Read(() => app.Desktop.StartsAtLogin));
	}

	[Fact]
	public async Task PairingWithAnotherServerLeavesTheServerOnThisMachineRunning()
	{
		var app = await StartDesktopApp();
		var local = await LocalServers.Last;
		var remote = await StartServer();

		await app.Do(() => app.Desktop.PairWithAnotherServerCommand.ExecuteAsync(null));
		app.Read(() => app.Pairing.Link = remote.Link);
		await app.Do(() => app.Pairing.PairWithLinkCommand.ExecuteAsync(null));

		Assert.IsType<BotListViewModel>(app.Read(() => app.Main.Page));
		Assert.Null(app.Read(() => app.Main.Desktop));
		Assert.Equal(SetupState.Paired, await remote.Setup());
		Assert.False(local.Stopping);
	}

	private sealed class EndsAtOnce : Desktop.IServerLauncher, Desktop.IStartedServer
	{
		public Task<int> Exited => Task.FromResult(1);

		public Desktop.IStartedServer Start(string dataDirectory) => this;
	}

	private string OwnerLinkFile => Path.Combine(LocalDataDirectory, "owner-pairing-link");
}
