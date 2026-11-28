using System.Globalization;
using Fossegrim.App.Bots;
using Fossegrim.App.Texts;

namespace Fossegrim.App.Tests;

/// <summary>Every user of the app chooses the language of the app on this machine.</summary>
[Collection(nameof(AppLanguageCollection))]
public sealed class AppLanguageTests : AppTest
{
	private const string ConnectedInEnglish = "Connected to the server";
	private const string ConnectedInGerman = "Mit dem Server verbunden";

	private static readonly CultureInfo SystemGerman = CultureInfo.GetCultureInfo("de-DE");
	private static readonly CultureInfo SystemEnglish = CultureInfo.GetCultureInfo("en-US");

	[Theory]
	[InlineData("en-US", ConnectedInEnglish)]
	[InlineData("de-DE", ConnectedInGerman)]
	public async Task AppFollowsTheSystemLanguageByDefault(string system, string connected)
	{
		var app = await LiveApp(CultureInfo.GetCultureInfo(system));

		Assert.Equal(AppLanguage.System, app.Read(() => app.Main.AppLanguage));
		Assert.Equal(connected, app.Read(() => app.BotList.StateText));
	}

	[Fact]
	public async Task ChosenLanguageAppliesAtOnce()
	{
		var app = await LiveApp(SystemEnglish);

		app.Read(() => app.Main.AppLanguage = AppLanguage.German);

		Assert.Equal(ConnectedInGerman, app.Read(() => app.BotList.StateText));

		app.Read(() => app.Main.AppLanguage = AppLanguage.English);

		Assert.Equal(ConnectedInEnglish, app.Read(() => app.BotList.StateText));
	}

	[Fact]
	public async Task ChoiceIsKeptOnThisMachine()
	{
		var app = await LiveApp(SystemEnglish);
		app.Read(() => app.Main.AppLanguage = AppLanguage.German);
		await app.DisposeAsync();

		var again = await StartApp(systemLanguage: SystemEnglish);

		Assert.Equal(AppLanguage.German, again.Read(() => again.Main.AppLanguage));
		await again.Shows(() => again.BotList.StateText, text => text == ConnectedInGerman);
	}

	[Fact]
	public async Task SystemLanguageCanBeChosenAgain()
	{
		var app = await LiveApp(SystemGerman);
		app.Read(() => app.Main.AppLanguage = AppLanguage.English);

		app.Read(() => app.Main.AppLanguage = AppLanguage.System);
		await app.DisposeAsync();

		var again = await StartApp(systemLanguage: SystemGerman);
		Assert.Equal(AppLanguage.System, again.Read(() => again.Main.AppLanguage));
		await again.Shows(() => again.BotList.StateText, text => text == ConnectedInGerman);
	}

	private async Task<TestApp> LiveApp(CultureInfo system)
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		var app = await StartApp(systemLanguage: system);
		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);
		return app;
	}
}

/// <summary>The language of the app is the one of the whole process, so these tests run alone.</summary>
[CollectionDefinition(nameof(AppLanguageCollection), DisableParallelization = true)]
public sealed class AppLanguageCollection;
