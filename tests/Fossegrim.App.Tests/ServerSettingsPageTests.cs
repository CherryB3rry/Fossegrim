using Fossegrim.App.Bots;
using Fossegrim.App.Settings;
using Fossegrim.Contracts;
using Fossegrim.Server.Tests;

namespace Fossegrim.App.Tests;

/// <summary>An Owner sets what applies to every bot of the server, such as the language they write in chat.</summary>
public sealed class ServerSettingsPageTests : AppTest
{
	private static readonly Core.Bots.ChatTarget Alice = new Core.Bots.ChatTarget.User("7");

	[Fact]
	public async Task PageShowsTheChatLanguageOfTheServer()
	{
		var (_, app, settings) = await OpenSettings();

		Assert.Equal(Language.English, app.Read(() => settings.ChatLanguage));
		Assert.Null(app.Read(() => settings.Problem));
	}

	[Theory]
	[InlineData(Language.German, "Gerade läuft nichts.")]
	[InlineData(Language.English, "Nothing is playing.")]
	public async Task ChosenChatLanguageIsUsedByTheNextChatMessage(Language language, string reply)
	{
		var (server, app, settings) = await OpenSettings(start: language == Language.English ? Language.German : Language.English);

		await app.Do(() =>
		{
			settings.ChatLanguage = language;
			return settings.SaveCommand.ExecuteAsync(null);
		});

		Assert.Null(app.Read(() => settings.Problem));
		server.Voice.Connection.Say("!skip");
		Assert.Equal(new SentChat(Alice, reply), await server.Voice.Connection.NextChat());
	}

	[Fact]
	public async Task OperatorDoesNotSeeTheServerSettings()
	{
		var server = await StartServer();
		var owner = await server.PairWithoutApp();
		await PairAndClose(await server.OperatorLink(owner));
		var app = await StartApp();
		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);

		await app.Do(() => app.BotList.OpenServerSettingsCommand.ExecuteAsync(null));

		Assert.Null(app.Read(() => app.BotList.Dialog));
	}

	private async Task<(RunningServer Server, TestApp App, ServerSettingsViewModel Settings)> OpenSettings(
		Language start = Language.English)
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		await server.CreateConnectedBot(Token, "Music");
		if (start != Language.English)
			await server.SetChatLanguage(Token, start);
		var app = await StartApp();
		await app.Shows(() => app.BotList.Bots.SingleOrDefault()?.State, state => state == ConnectionState.Connected);

		await app.Do(() => app.BotList.OpenServerSettingsCommand.ExecuteAsync(null));

		var page = Assert.IsType<ServerSettingsViewModel>(app.Read(() => app.BotList.Dialog));
		await app.Shows(() => page.IsLoaded, loaded => loaded);
		return (server, app, page);
	}
}
