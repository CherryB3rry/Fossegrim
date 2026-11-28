using Fossegrim.App.Bots;
using Fossegrim.App.Pairing;

namespace Fossegrim.App.Tests;

public sealed class TokenStorageTests : AppTest
{
	[Fact]
	public async Task TokenIsKeptInTheKeyStoreOnly()
	{
		var server = await StartServer();
		var app = await StartApp();

		await Pair(app, server);

		Assert.Matches("^.{20,}$", Token);
		Assert.All(Directory.GetFiles(AppDirectory, "*", SearchOption.AllDirectories),
			file => Assert.DoesNotContain(Token, File.ReadAllText(file)));
		Assert.Null(app.Read(() => app.Main.Notice));
	}

	[Fact]
	public async Task AppStartedAgainIsStillPaired()
	{
		var server = await StartServer();
		await using (var first = await TestApp.Start(AppDirectory, KeyStore, Clock))
			await Pair(first, server);

		var again = await StartApp();

		Assert.IsType<BotListViewModel>(again.Read(() => again.Main.Page));
	}

	[Fact]
	public async Task AppWhoseTokenIsGoneHasToPairAgain()
	{
		var server = await StartServer();
		await using (var first = await TestApp.Start(AppDirectory, KeyStore, Clock))
			await Pair(first, server);
		KeyStore.Delete(Assert.Single(KeyStore.Secrets).Key);

		var again = await StartApp();

		Assert.IsType<PairingViewModel>(again.Read(() => again.Main.Page));
	}

	[Fact]
	public async Task WithoutKeyStoreTheTokenIsInAPrivateFileAndTheUserIsToldOnce()
	{
		KeyStore.Available = false;
		var server = await StartServer();
		await using (var first = await TestApp.Start(AppDirectory, KeyStore, Clock))
		{
			await Pair(first, server);
			Assert.NotNull(first.Read(() => first.Main.Notice));
		}

		var again = await StartApp();

		Assert.IsType<BotListViewModel>(again.Read(() => again.Main.Page));
		Assert.Null(again.Read(() => again.Main.Notice));
		var file = Assert.Single(Directory.GetFiles(AppDirectory), path => File.ReadAllText(path).Contains("device-"));
		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
				File.GetUnixFileMode(AppDirectory));
		}
	}

	[Fact]
	public async Task WithoutKeyStoreAndWithoutFallbackPairingFailsVisibly()
	{
		KeyStore.Available = false;
		var server = await StartServer();
		var app = await StartApp(privateFileFallback: false);

		await Pair(app, server);

		Assert.Equal(PairingProblem.TokenNotStored, app.Read(() => app.Pairing.Problem));
	}

	private static async Task Pair(TestApp app, RunningServer server)
	{
		app.Read(() => app.Pairing.Link = server.Link);
		await app.Do(() => app.Pairing.PairWithLinkCommand.ExecuteAsync(null));
	}
}
