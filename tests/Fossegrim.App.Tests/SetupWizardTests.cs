using Fossegrim.App.Setup;
using Fossegrim.Contracts;

namespace Fossegrim.App.Tests;

public sealed class SetupWizardTests : AppTest
{
	private const string Ffmpeg = "ffmpeg version 9.1 Copyright (c) 2000-2026 the FFmpeg developers\n";

	// A throwaway test identity that no bot uses.
	private const string Identity =
		"254V8iF6ME5jsIqDqS6DdAnGrWg9vwxRUARke2IFRQlAeXMTTXBlcFRjIztHMwEEVGQBMHh4Bl1dYRwiUn0Jc3F1fBtpf0dmB114KT5gETEMFSJlR1hTFFxHLV4Xdn1ACHlJV35yY2xmYlBBaUVBL25sSm5pNXRWZGxTY0dON2FOWEM1YzVXOHdxdjRkTll2eUpXWWE5SDFxbz0=";

	[Fact]
	public async Task NewOwnerSetsUpTheFirstBotEntirelyInTheApp()
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		var app = await StartApp();

		var wizard = await OpenedWizard(app);
		Assert.Equal(SetupStep.Tools, app.Read(() => wizard.Step));
		await app.Do(() => wizard.NextCommand.ExecuteAsync(null));
		Assert.Equal(SetupStep.Server, app.Read(() => wizard.Step));
		app.Read(() =>
		{
			wizard.ServerAddress = "ts.example.net";
			wizard.ServerPassword = "secret-server-pw";
			wizard.Nickname = "Music";
			wizard.Channel = "Lobby/Music";
			return 0;
		});
		await app.Do(() => wizard.NextCommand.ExecuteAsync(null));
		Assert.Equal(SetupStep.Identity, app.Read(() => wizard.Step));
		Assert.False(app.Read(() => wizard.ImportIdentity));
		await app.Do(() => wizard.CreateCommand.ExecuteAsync(null));

		var bot = await app.Shows(() => app.BotList.Bots.SingleOrDefault(), b => b?.State == ConnectionState.Connected);
		Assert.Equal("Music", app.Read(() => bot!.Nickname));
		Assert.Null(app.Read(() => app.BotList.Dialog));
		var connected = server.Voice.Connection.Settings!;
		Assert.Equal("ts.example.net", connected.ServerAddress);
		Assert.Equal("Lobby/Music", connected.Channel);
		Assert.Equal("secret-server-pw", connected.ServerPassword?.Reveal());
		Assert.Matches(@"^\d+V", connected.Identity.Reveal());
	}

	[Fact]
	public async Task WizardShowsMissingToolsWithHowToInstallThemAndChecksAgain()
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		var app = await StartApp();
		var wizard = await OpenedWizard(app);

		var ffmpeg = await app.Shows(() => wizard.Ffmpeg, tool => tool.State != ToolState.Checking);
		Assert.Equal(ToolState.Missing, app.Read(() => ffmpeg.State));
		Assert.Contains("ffmpeg", app.Read(() => ffmpeg.Hint));
		Assert.Equal(ToolState.Missing, app.Read(() => wizard.YtDlp.State));
		Assert.NotNull(app.Read(() => wizard.YtDlp.Hint));
		Assert.True(app.Read(() => wizard.ToolsMissing));

		server.Install("ffmpeg", Ffmpeg);
		await app.Do(() => wizard.CheckToolsAgainCommand.ExecuteAsync(null));

		Assert.Equal(ToolState.Found, app.Read(() => ffmpeg.State));
		Assert.Equal("9.1", app.Read(() => ffmpeg.Version));
		Assert.Null(app.Read(() => ffmpeg.Hint));
	}

	[Fact]
	public async Task WizardImportsAnIdentity()
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		var app = await StartApp();
		var wizard = await WizardAtIdentity(app);

		app.Read(() =>
		{
			wizard.ImportIdentity = true;
			wizard.Identity = Identity;
			return 0;
		});
		await app.Do(() => wizard.CreateCommand.ExecuteAsync(null));

		await app.Shows(() => app.BotList.Bots.SingleOrDefault()?.State, state => state == ConnectionState.Connected);
		Assert.Equal(Identity, server.Voice.Connection.Settings!.Identity.Reveal());
	}

	[Fact]
	public async Task IdentityThatIsRefusedCanBeCorrectedWithoutASecondBot()
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		var app = await StartApp();
		var wizard = await WizardAtIdentity(app);
		app.Read(() =>
		{
			wizard.ImportIdentity = true;
			wizard.Identity = "not an identity";
			return 0;
		});

		await app.Do(() => wizard.CreateCommand.ExecuteAsync(null));

		Assert.Equal(SetupStep.Identity, app.Read(() => wizard.Step));
		Assert.Contains("identity", app.Read(() => wizard.Problem));
		Assert.Same(wizard, app.Read(() => app.BotList.Dialog));

		app.Read(() => wizard.Identity = Identity);
		await app.Do(() => wizard.CreateCommand.ExecuteAsync(null));

		await app.Shows(() => app.BotList.Bots.SingleOrDefault()?.State, state => state == ConnectionState.Connected);
		Assert.Single(await server.Bots(Token));
		Assert.Equal(Identity, server.Voice.Connection.Settings!.Identity.Reveal());
	}

	[Fact]
	public async Task WizardDoesNotGoOnWithoutAddressOrWithAShortNickname()
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		var app = await StartApp();
		var wizard = await OpenedWizard(app);
		await app.Do(() => wizard.NextCommand.ExecuteAsync(null));

		app.Read(() => wizard.Nickname = "Music");
		await app.Do(() => wizard.NextCommand.ExecuteAsync(null));
		Assert.Equal(SetupStep.Server, app.Read(() => wizard.Step));
		Assert.NotNull(app.Read(() => wizard.Problem));

		app.Read(() =>
		{
			wizard.ServerAddress = "ts.example.net";
			wizard.Nickname = "M";
			return 0;
		});
		await app.Do(() => wizard.NextCommand.ExecuteAsync(null));
		Assert.Equal(SetupStep.Server, app.Read(() => wizard.Step));
		Assert.NotNull(app.Read(() => wizard.Problem));
	}

	[Fact]
	public async Task WizardOpensOnItsOwnOnlyWhileTheServerHasNoBot()
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		await server.CreateConnectedBot(Token);
		var app = await StartApp();

		await app.Shows(() => app.BotList.Bots.Count, count => count == 1);
		Assert.Null(app.Read(() => app.BotList.Dialog));
		Assert.True(app.Read(() => app.BotList.CanManageBots));

		await app.Do(() => app.BotList.NewBotCommand.ExecuteAsync(null));

		var wizard = Assert.IsType<SetupWizardViewModel>(app.Read(() => app.BotList.Dialog));
		await app.Do(() => wizard.CancelCommand.ExecuteAsync(null));
		Assert.Null(app.Read(() => app.BotList.Dialog));
	}

	[Fact]
	public async Task OperatorGetsNoWizard()
	{
		var server = await StartServer();
		var owner = await server.PairWithoutApp();
		await PairAndClose(await server.OperatorLink(owner));
		var app = await StartApp();

		await app.Shows(() => app.BotList.State, state => state == Bots.LinkState.Live);

		Assert.Null(app.Read(() => app.BotList.Dialog));
		Assert.False(app.Read(() => app.BotList.CanManageBots));
	}

	private static async Task<SetupWizardViewModel> OpenedWizard(TestApp app) =>
		(await app.Shows(() => app.BotList.Dialog as SetupWizardViewModel, wizard => wizard is not null))!;

	private static async Task<SetupWizardViewModel> WizardAtIdentity(TestApp app)
	{
		var wizard = await OpenedWizard(app);
		await app.Do(() => wizard.NextCommand.ExecuteAsync(null));
		app.Read(() =>
		{
			wizard.ServerAddress = "ts.example.net";
			wizard.Nickname = "Music";
			return 0;
		});
		await app.Do(() => wizard.NextCommand.ExecuteAsync(null));
		Assert.Equal(SetupStep.Identity, app.Read(() => wizard.Step));
		return wizard;
	}
}
