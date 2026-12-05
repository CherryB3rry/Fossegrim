using Fossegrim.App.Bots;
using Fossegrim.Contracts;

namespace Fossegrim.App.Tests;

public sealed class BotSettingsTests : AppTest
{
	// A throwaway test identity that no bot uses.
	private const string Identity =
		"254V8iF6ME5jsIqDqS6DdAnGrWg9vwxRUARke2IFRQlAeXMTTXBlcFRjIztHMwEEVGQBMHh4Bl1dYRwiUn0Jc3F1fBtpf0dmB114KT5gETEMFSJlR1hTFFxHLV4Xdn1ACHlJV35yY2xmYlBBaUVBL25sSm5pNXRWZGxTY0dON2FOWEM1YzVXOHdxdjRkTll2eUpXWWE5SDFxbz0=";

	[Fact]
	public async Task SettingsShowTheBotAndSecretsOnlyAsSetOrNotSet()
	{
		var (_, app, settings) = await OpenSettings();

		Assert.Equal("ts.example.net", app.Read(() => settings.ServerAddress));
		Assert.Equal("Music", app.Read(() => settings.Nickname));
		Assert.Equal("", app.Read(() => settings.Channel));
		Assert.Equal(SecretState.NotSet, app.Read(() => settings.ServerPasswordState));
		Assert.Equal(SecretState.NotSet, app.Read(() => settings.ChannelPasswordState));
		Assert.Equal(SecretState.Set, app.Read(() => settings.IdentityState));
		Assert.Equal("", app.Read(() => settings.NewServerPassword));
		Assert.Equal("", app.Read(() => settings.NewIdentity));
	}

	[Fact]
	public async Task OwnerChangesEverySettingAndTheBotUsesItOnTheNextConnect()
	{
		var (server, app, settings) = await OpenSettings();
		app.Read(() =>
		{
			settings.ServerAddress = "voice.example.org:9988";
			settings.Nickname = "Radio";
			settings.Channel = "Lobby/Music";
			settings.NewServerPassword = "server-pw";
			settings.NewChannelPassword = "channel-pw";
			settings.NewIdentity = Identity;
			return 0;
		});

		await app.Do(() => settings.SaveCommand.ExecuteAsync(null));

		Assert.Null(app.Read(() => settings.Problem));
		Assert.Equal(SecretState.Set, app.Read(() => settings.ServerPasswordState));
		Assert.Equal(SecretState.Set, app.Read(() => settings.ChannelPasswordState));
		Assert.Equal("", app.Read(() => settings.NewServerPassword));
		Assert.Equal("", app.Read(() => settings.NewIdentity));
		var bot = app.Read(() => app.BotList.Bots.Single());
		await app.Do(() => app.BotList.DisconnectCommand.ExecuteAsync(bot));
		await app.Do(() => app.BotList.ConnectCommand.ExecuteAsync(bot));
		await app.Shows(() => bot.State, state => state == ConnectionState.Connected);
		var used = server.Voice.Connection.Settings!;
		Assert.Equal("voice.example.org:9988", used.ServerAddress);
		Assert.Equal("Radio", used.Nickname);
		Assert.Equal("Lobby/Music", used.Channel);
		Assert.Equal("server-pw", used.ServerPassword?.Reveal());
		Assert.Equal("channel-pw", used.ChannelPassword?.Reveal());
		Assert.Equal(Identity, used.Identity.Reveal());
	}

	[Fact]
	public async Task OwnerDecidesWhetherTheBotConnectsWhenTheServerStarts()
	{
		var (server, app, settings) = await OpenSettings();
		Assert.True(app.Read(() => settings.ConnectOnStart));

		app.Read(() => settings.ConnectOnStart = false);
		await app.Do(() => settings.SaveCommand.ExecuteAsync(null));

		Assert.Null(app.Read(() => settings.Problem));
		Assert.False((await server.SettingsOf(Token, settings.Bot)).ConnectOnStart);
		Assert.False(app.Read(() => settings.ConnectOnStart));
	}

	[Fact]
	public async Task PasswordIsKeptUnlessItIsRemoved()
	{
		var (server, app, settings) = await OpenSettings();
		app.Read(() => settings.NewServerPassword = "server-pw");
		await app.Do(() => settings.SaveCommand.ExecuteAsync(null));

		app.Read(() => settings.Nickname = "Radio");
		await app.Do(() => settings.SaveCommand.ExecuteAsync(null));
		Assert.Equal(SecretState.Set, app.Read(() => settings.ServerPasswordState));

		app.Read(() => settings.RemoveServerPassword = true);
		await app.Do(() => settings.SaveCommand.ExecuteAsync(null));

		Assert.Equal(SecretState.NotSet, app.Read(() => settings.ServerPasswordState));
		Assert.False(app.Read(() => settings.RemoveServerPassword));
		Assert.Equal(SecretState.NotSet, (await server.SettingsOf(Token, settings.Bot)).ServerPassword);
	}

	[Fact]
	public async Task NewAddressWarnsThatThePasswordsGoUnlessGivenAgain()
	{
		var (_, app, settings) = await OpenSettings();
		app.Read(() => settings.NewServerPassword = "server-pw");
		await app.Do(() => settings.SaveCommand.ExecuteAsync(null));
		Assert.False(app.Read(() => settings.PasswordsGoWithTheAddress));

		app.Read(() => settings.ServerAddress = "voice.example.org");
		Assert.True(app.Read(() => settings.PasswordsGoWithTheAddress));
		await app.Do(() => settings.SaveCommand.ExecuteAsync(null));

		Assert.Equal(SecretState.NotSet, app.Read(() => settings.ServerPasswordState));
	}

	[Fact]
	public async Task RefusedSettingsShowWhyAndChangeNothing()
	{
		var (server, app, settings) = await OpenSettings();
		app.Read(() => settings.Nickname = "M");

		await app.Do(() => settings.SaveCommand.ExecuteAsync(null));

		Assert.NotNull(app.Read(() => settings.Problem));
		Assert.Equal("Music", (await server.SettingsOf(Token, settings.Bot)).Nickname);

		app.Read(() =>
		{
			settings.Nickname = "Radio";
			settings.NewIdentity = "not an identity";
			return 0;
		});
		await app.Do(() => settings.SaveCommand.ExecuteAsync(null));
		Assert.Contains("identity", app.Read(() => settings.Problem));
	}

	[Fact]
	public async Task SettingsAreClosedAgain()
	{
		var (_, app, settings) = await OpenSettings();

		await app.Do(() => settings.CloseCommand.ExecuteAsync(null));

		Assert.Null(app.Read(() => app.BotList.Dialog));
	}

	[Fact]
	public async Task OperatorCannotOpenTheSettings()
	{
		var server = await StartServer();
		var owner = await server.PairWithoutApp();
		await server.CreateConnectedBot(owner);
		await PairAndClose(await server.OperatorLink(owner));
		var app = await StartApp();
		var bot = await app.Shows(() => app.BotList.Bots.SingleOrDefault(), b => b?.State == ConnectionState.Connected);

		await app.Do(() => app.BotList.OpenSettingsCommand.ExecuteAsync(bot));

		Assert.Null(app.Read(() => app.BotList.Dialog));
	}

	private async Task<(RunningServer Server, TestApp App, BotSettingsViewModel Settings)> OpenSettings()
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		await server.CreateConnectedBot(Token, "Music");
		var app = await StartApp();
		var bot = await app.Shows(() => app.BotList.Bots.SingleOrDefault(), b => b?.State == ConnectionState.Connected);

		await app.Do(() => app.BotList.OpenSettingsCommand.ExecuteAsync(bot));

		var settings = Assert.IsType<BotSettingsViewModel>(app.Read(() => app.BotList.Dialog));
		await app.Shows(() => settings.IsLoaded, loaded => loaded);
		return (server, app, settings);
	}
}
