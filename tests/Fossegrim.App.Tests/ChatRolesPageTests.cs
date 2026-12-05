using Fossegrim.Server.Tests;
using Fossegrim.App.Bots;
using Fossegrim.Contracts;

namespace Fossegrim.App.Tests;

/// <summary>An Owner decides who may control a bot in TeamSpeak chat.</summary>
public sealed class ChatRolesPageTests : AppTest
{
	[Fact]
	public async Task PageAsksWhoControlsTheBotInChat()
	{
		var (_, app, roles) = await OpenRoles();

		Assert.Equal(ChatControlMode.Everyone, app.Read(() => roles.Mode));
		Assert.True(app.Read(() => roles.ChannelOnly));
		Assert.True(app.Read(() => roles.ListenersMayPlay));
		Assert.Null(app.Read(() => roles.Problem));
	}

	[Fact]
	public async Task AnswerAndSwitchesTakeEffectAtOnce()
	{
		var (server, app, roles) = await OpenRoles();

		await app.Do(() =>
		{
			roles.Mode = ChatControlMode.Nobody;
			roles.ChannelOnly = false;
			roles.ListenersMayPlay = false;
			return roles.SaveCommand.ExecuteAsync(null);
		});

		var saved = await server.RolesOf(Token, roles.Bot);
		Assert.Equal(ChatControlMode.Nobody, saved.Mode);
		Assert.False(saved.ChannelOnly);
		Assert.False(saved.ListenersMayPlay);
		Assert.Null(app.Read(() => roles.Problem));
	}

	[Fact]
	public async Task DjGroupsArePickedFromTheGroupsOfTheServer()
	{
		var (server, app, roles) = await OpenRoles(voice => voice.ServerGroups = [new("6", "DJ"), new("8", "Guest")]);

		Assert.Equal(["DJ", "Guest"], app.Read(() => roles.Groups.Select(group => group.Name).ToList()));
		await app.Do(() =>
		{
			roles.IsSelected = true;
			roles.Groups[0].IsDj = true;
			return roles.SaveCommand.ExecuteAsync(null);
		});

		var saved = await server.RolesOf(Token, roles.Bot);
		Assert.Equal(ChatControlMode.Selected, saved.Mode);
		Assert.Equal(["6"], saved.DjGroups);
	}

	[Fact]
	public async Task OnlineUserIsMadeDjWithOneClick()
	{
		var (server, app, roles) = await OpenRoles(voice =>
			voice.OnlineUsers = [new("alice-unique-id=", "Alice"), new("bob-unique-id=", "Bob")]);
		await app.Do(() =>
		{
			roles.IsSelected = true;
			return roles.SaveCommand.ExecuteAsync(null);
		});
		var alice = app.Read(() => roles.OnlineUsers.Single(user => user.Nickname == "Alice"));
		Assert.True(app.Read(() => roles.HasNoDjUsers));

		await app.Do(() => roles.MakeDjCommand.ExecuteAsync(alice));

		Assert.Equal(["alice-unique-id="], (await server.RolesOf(Token, roles.Bot)).DjUsers);
		Assert.Equal(["Alice"], app.Read(() => roles.DjUsers.Select(dj => dj.Name).ToList()));
		Assert.True(app.Read(() => alice.IsDj));
		Assert.False(app.Read(() => roles.HasNoDjUsers));
		var dj = app.Read(() => roles.DjUsers.Single());
		await app.Do(() => roles.RemoveDjCommand.ExecuteAsync(dj));
		Assert.Empty((await server.RolesOf(Token, roles.Bot)).DjUsers!);
		Assert.False(app.Read(() => alice.IsDj));
		Assert.True(app.Read(() => roles.HasNoDjUsers));
	}

	[Fact]
	public async Task WithoutConnectionTheChosenGroupsAndUsersAreShownByTheirIds()
	{
		var (_, app, roles) = await OpenRoles(connected: false,
			roles: new ChatRoles(ChatControlMode.Selected, ["6"], ["carol-unique-id="], true, true));

		Assert.True(app.Read(() => roles.ServerListsUnknown));
		var group = app.Read(() => roles.Groups.Single());
		Assert.Equal(("6", true), app.Read(() => (group.Name, group.IsDj)));
		Assert.Equal(["carol-unique-id="], app.Read(() => roles.DjUsers.Select(dj => dj.Name).ToList()));
		Assert.Empty(app.Read(() => roles.OnlineUsers));
	}

	[Fact]
	public async Task OperatorCannotOpenTheRoles()
	{
		var server = await StartServer();
		var owner = await server.PairWithoutApp();
		await server.CreateConnectedBot(owner);
		await PairAndClose(await server.OperatorLink(owner));
		var app = await StartApp();
		var bot = await app.Shows(() => app.BotList.Bots.SingleOrDefault(), b => b?.State == ConnectionState.Connected);

		await app.Do(() => app.BotList.OpenRolesCommand.ExecuteAsync(bot));

		Assert.Null(app.Read(() => app.BotList.Dialog));
	}

	private async Task<(RunningServer Server, TestApp App, ChatRolesViewModel Roles)> OpenRoles(
		Action<FakeVoice>? voice = null, bool connected = true, ChatRoles? roles = null)
	{
		var server = await StartServer();
		voice?.Invoke(server.Voice);
		await PairAndClose(server.Link);
		var id = await server.CreateConnectedBot(Token, "Music");
		if (roles is not null)
			await server.SetRoles(Token, id, roles);
		if (!connected)
			await server.Disconnect(Token, id);
		var app = await StartApp();
		var bot = await app.Shows(() => app.BotList.Bots.SingleOrDefault(),
			b => b?.State == (connected ? ConnectionState.Connected : ConnectionState.Stopped));

		await app.Do(() => app.BotList.OpenRolesCommand.ExecuteAsync(bot));

		var page = Assert.IsType<ChatRolesViewModel>(app.Read(() => app.BotList.Dialog));
		await app.Shows(() => page.IsLoaded, loaded => loaded);
		return (server, app, page);
	}
}
