using Fossegrim.App.Bots;
using Fossegrim.Contracts;

namespace Fossegrim.App.Tests;

/// <summary>An Owner manages the devices paired with the server and adds new ones.</summary>
public sealed class DevicesPageTests : AppTest
{
	[Fact]
	public async Task PageListsEveryDeviceWithItsRoleAndLastSeen()
	{
		var (_, app, devices) = await OpenDevices(laptop: true);

		Assert.Equal(["Test PC", "Laptop"], app.Read(() => devices.Devices.Select(device => device.Name).ToList()));
		Assert.Equal([DeviceRole.Owner, DeviceRole.Operator], app.Read(() => devices.Devices.Select(device => device.Role).ToList()));
		Assert.Equal([true, false], app.Read(() => devices.Devices.Select(device => device.IsThisDevice).ToList()));
		Assert.All(app.Read(() => devices.Devices.Select(device => device.LastSeenText).ToList()), Assert.NotEmpty);
	}

	[Fact]
	public async Task OwnerRenamesAndPromotesADevice()
	{
		var (server, app, devices) = await OpenDevices(laptop: true);
		var laptop = app.Read(() => devices.Devices.Single(device => device.Name == "Laptop"));

		await app.Do(() =>
		{
			laptop.Name = "Work laptop";
			return devices.RenameCommand.ExecuteAsync(laptop);
		});
		await app.Do(() => devices.PromoteCommand.ExecuteAsync(laptop));

		var saved = (await server.Devices(Token)).Single(device => device.Id == laptop.Id);
		Assert.Equal(("Work laptop", DeviceRole.Owner), (saved.Name, saved.Role));
		var shown = await app.Shows(() => devices.Devices.Single(device => device.Id == laptop.Id),
			device => device.Role == DeviceRole.Owner);
		Assert.False(app.Read(() => shown.CanPromote));
		Assert.Null(app.Read(() => devices.Problem));
	}

	[Fact]
	public async Task OwnerRevokesADevice()
	{
		var (server, app, devices) = await OpenDevices(laptop: true);
		var laptop = app.Read(() => devices.Devices.Single(device => device.Name == "Laptop"));

		await app.Do(() => devices.RevokeCommand.ExecuteAsync(laptop));

		Assert.Equal(["Test PC"], (await server.Devices(Token)).Select(device => device.Name));
		await app.Shows(() => devices.Devices.Count, count => count == 1);
	}

	[Fact]
	public async Task ThisDeviceCannotBeRevokedFromItself()
	{
		var (server, app, devices) = await OpenDevices(laptop: true);
		var self = app.Read(() => devices.Devices.Single(device => device.IsThisDevice));

		Assert.False(app.Read(() => self.CanRevoke));
		Assert.True(app.Read(() => devices.Devices.Single(device => !device.IsThisDevice).CanRevoke));
		await app.Do(() => devices.RevokeCommand.ExecuteAsync(self));

		Assert.Equal(["Test PC", "Laptop"], (await server.Devices(Token)).Select(device => device.Name));
		Assert.Equal(2, app.Read(() => devices.Devices.Count));
	}

	[Fact]
	public async Task RefusalIsShown()
	{
		var (server, app, devices) = await OpenDevices(laptop: true);
		var laptop = app.Read(() => devices.Devices.Single(device => device.Name == "Laptop"));
		await server.Revoke(Token, "Laptop");

		await app.Do(() => devices.RevokeCommand.ExecuteAsync(laptop));

		Assert.NotNull(app.Read(() => devices.Problem));
	}

	[Fact]
	public async Task ListFollowsChangesOfOtherOwners()
	{
		var (server, app, devices) = await OpenDevices();

		await server.PairDevice(Token, DeviceRole.Operator, "Laptop");

		await app.Shows(() => devices.Devices.Select(device => device.Name).ToList(), names => names.Contains("Laptop"));
	}

	[Theory]
	[InlineData(DeviceRole.Operator)]
	[InlineData(DeviceRole.Owner)]
	public async Task PairingCodeIsShownAsLink(DeviceRole role)
	{
		var (server, app, devices) = await OpenDevices();

		await app.Do(() => devices.CreateCodeCommand.ExecuteAsync(role));

		var code = app.Read(() => devices.Code)!;
		Assert.StartsWith("fossegrim://", code.Link, StringComparison.Ordinal);
		Assert.Contains($"code={code.Code}", code.Link, StringComparison.Ordinal);
		Assert.Equal(role, code.Role);
		Assert.NotEmpty(app.Read(() => devices.CodeText!));
		Assert.Equal(role, await server.PairWithCode(code.Code, "Phone"));
	}

	[Fact]
	public async Task OperatorDoesNotSeeTheOwnerPages()
	{
		var server = await StartServer();
		var owner = await server.PairWithoutApp();
		await PairAndClose(await server.OperatorLink(owner));
		var app = await StartApp();
		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);

		await app.Do(() => app.BotList.OpenDevicesCommand.ExecuteAsync(null));

		Assert.False(app.Read(() => app.BotList.CanManageBots));
		Assert.Null(app.Read(() => app.BotList.Dialog));
	}

	[Fact]
	public async Task PromotedDeviceGetsTheOwnerPagesAtOnce()
	{
		var server = await StartServer();
		var owner = await server.PairWithoutApp();
		await PairAndClose(await server.OperatorLink(owner));
		var app = await StartApp();
		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);

		await server.Promote(owner, "Test PC");

		await app.Shows(() => app.BotList.CanManageBots, can => can);
	}

	[Fact]
	public async Task PromotionWhileTheAppWasClosedIsKnownOnStart()
	{
		var server = await StartServer();
		var owner = await server.PairWithoutApp();
		await PairAndClose(await server.OperatorLink(owner));
		await server.Promote(owner, "Test PC");

		var app = await StartApp();

		await app.Shows(() => app.BotList.CanManageBots, can => can);
	}

	private async Task<(RunningServer Server, TestApp App, DevicesViewModel Devices)> OpenDevices(bool laptop = false)
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		if (laptop)
			await server.PairDevice(Token, DeviceRole.Operator, "Laptop");
		var app = await StartApp();
		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);

		await app.Do(() => app.BotList.OpenDevicesCommand.ExecuteAsync(null));

		var page = Assert.IsType<DevicesViewModel>(app.Read(() => app.BotList.Dialog));
		await app.Shows(() => page.IsLoaded, loaded => loaded);
		return (server, app, page);
	}
}
