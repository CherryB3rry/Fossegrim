using Fossegrim.App.Bots;
using Fossegrim.Contracts;

namespace Fossegrim.App.Tests;

public sealed class PairingTests : AppTest
{
	[Fact]
	public async Task PastedLinkPairsTheDevice()
	{
		var server = await StartServer();
		var app = await StartApp();

		app.Read(() => app.Pairing.Link = server.Link);
		await app.Do(() => app.Pairing.PairWithLinkCommand.ExecuteAsync(null));

		Assert.IsType<BotListViewModel>(app.Read(() => app.Main.Page));
		Assert.Equal(SetupState.Paired, await server.Setup());
	}
}
