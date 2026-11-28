using Fossegrim.App.Bots;
using Fossegrim.App.Pairing;
using Fossegrim.Contracts;

namespace Fossegrim.App.Tests;

/// <summary>A device that an Owner revoked has lost its access, and the app pairs it again.</summary>
public sealed class RevokedDeviceTests : AppTest
{
	[Fact]
	public async Task DeviceRevokedWhileTheAppRunsHasToPairAgain()
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		var owner = await server.NewDevice(Token, DeviceRole.Owner, "Laptop");
		var app = await StartApp();
		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);

		await server.Revoke(owner, "Test PC");

		await app.Shows(() => app.Main.Page, page => page is PairingViewModel);
		Assert.NotNull(app.Read(() => app.Main.Notice));
		Assert.Empty(KeyStore.Secrets);
	}

	[Fact]
	public async Task DeviceRevokedWhileTheAppWasClosedHasToPairAgain()
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		var owner = await server.NewDevice(Token, DeviceRole.Owner, "Laptop");
		await server.Revoke(owner, "Test PC");

		var app = await StartApp();

		await app.Shows(() => app.Main.Page, page => page is PairingViewModel);
		Assert.Empty(KeyStore.Secrets);
		await app.DisposeAsync();
		var again = await StartApp();
		Assert.IsType<PairingViewModel>(again.Read(() => again.Main.Page));
	}

	[Fact]
	public async Task DesktopAppPairsAgainWithTheLinkOfTheServerStart()
	{
		await (await StartDesktopApp()).DisposeAsync();
		await (await LocalServers.Last).DisposeAsync();
		// Started at login: it writes a new link, which the app takes on its start.
		LocalServers.Start(LocalDataDirectory);
		var server = await LocalServers.Last;
		var owner = await server.NewDevice(Token, DeviceRole.Owner, "Laptop");
		var app = await StartDesktopApp();
		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);

		var revoked = Token;

		await server.Revoke(owner, "Test PC");

		await app.Shows(() => KeyStore.Secrets.Values.SingleOrDefault(), token => token is not null && token != revoked);
		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);
		Assert.Equal(["Laptop", "Test PC"], (await server.Devices(owner)).Select(device => device.Name).Order());
	}
}
