using Fossegrim.App.Bots;
using Fossegrim.Contracts;

namespace Fossegrim.App.Tests;

public sealed class BotControlTests : AppTest
{
	[Fact]
	public async Task FailedBotShowsItsReasonAndIsConnectedAgainFromTheApp()
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		await server.CreateConnectedBot(Token);
		var app = await StartApp();
		var bot = await app.Shows(() => app.BotList.Bots.SingleOrDefault(), b => b?.State == ConnectionState.Connected);
		Assert.False(app.Read(() => bot!.CanConnect));

		server.Voice.Connection.Lose("Kicked by an admin", Core.Bots.ConnectionFailure.KickedFromServer);
		await app.Shows(() => bot!.State, state => state == ConnectionState.Failed);
		Assert.Contains("Kicked by an admin", app.Read(() => bot!.Reason));
		Assert.True(app.Read(() => bot!.CanConnect));

		await app.Do(() => app.BotList.ConnectCommand.ExecuteAsync(bot));

		await app.Shows(() => bot!.State, state => state == ConnectionState.Connected);
		Assert.Null(app.Read(() => bot!.Reason));
	}

	[Fact]
	public async Task ConnectedBotIsDisconnectedFromTheApp()
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		await server.CreateConnectedBot(Token);
		var app = await StartApp();
		var bot = await app.Shows(() => app.BotList.Bots.SingleOrDefault(), b => b?.State == ConnectionState.Connected);
		Assert.True(app.Read(() => bot!.CanDisconnect));

		await app.Do(() => app.BotList.DisconnectCommand.ExecuteAsync(bot));

		await app.Shows(() => bot!.State, state => state == ConnectionState.Stopped);
		Assert.False(app.Read(() => bot!.CanDisconnect));
		Assert.True(app.Read(() => bot!.CanConnect));
	}
}
