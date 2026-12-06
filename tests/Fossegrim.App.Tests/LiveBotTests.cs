using Fossegrim.App.Bots;
using Fossegrim.App.Texts;
using Fossegrim.Contracts;

namespace Fossegrim.App.Tests;

public sealed class LiveBotTests : AppTest
{
	[Fact]
	public async Task ShowsTheBotsOfTheServerWithTheirConnectionState()
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		await server.CreateConnectedBot(Token, "Music");

		var app = await StartApp();

		var bot = await app.Shows(() => Bots(app).SingleOrDefault(), b => b?.State == ConnectionState.Connected);
		Assert.Equal("Music", app.Read(() => bot!.Nickname));
		Assert.Equal(LinkState.Live, app.Read(() => app.BotList.State));
	}

	[Fact]
	public async Task ChangesOfTheConnectionArriveAsEvents()
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		var id = await server.CreateConnectedBot(Token);
		var app = await StartApp();
		await app.Shows(() => Bots(app).SingleOrDefault()?.State, state => state == ConnectionState.Connected);

		server.Voice.Connection.Lose("Kicked by an admin", Core.Bots.ConnectionFailure.KickedFromServer);

		var bot = await app.Shows(() => Bots(app).Single(), b => b.State == ConnectionState.Failed);
		Assert.Contains("Kicked by an admin", app.Read(() => bot.Reason));

		await server.Connect(Token, id);

		await app.Shows(() => bot.State, state => state == ConnectionState.Connected);
		Assert.Null(app.Read(() => bot.Reason));
	}

	[Fact]
	public async Task AfterANetworkDropTheStateIsLoadedOnceAndEventsFollow()
	{
		var server = await StartServer();
		await using var network = new TcpRelay(server.Address.Port);
		await PairAndClose(server.LinkTo(network.Port));
		var id = await server.CreateConnectedBot(Token);
		await server.LogRequests(Token);
		var app = await StartApp();
		await app.Shows(() => Bots(app).SingleOrDefault()?.State, state => state == ConnectionState.Connected);

		network.Cut();
		await app.Shows(() => app.BotList.State, state => state == LinkState.Reconnecting);
		server.Voice.Connection.Lose("Kicked while the app was away", Core.Bots.ConnectionFailure.KickedFromServer);
		var loadsBefore = StateLoads(server, id);
		network.Restore();

		await app.Shows(() => Bots(app).Single().State, state => state == ConnectionState.Failed);
		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);
		Assert.Equal(1, StateLoads(server, id) - loadsBefore);

		await server.Connect(Token, id);
		await app.Shows(() => Bots(app).Single().State, state => state == ConnectionState.Connected);
		Assert.Equal(1, StateLoads(server, id) - loadsBefore);
	}

	[Fact]
	public async Task ServerThatHangsUpBeforeTheHandshakeIsTriedAgain()
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		server.HangsUpOnEvents = true;

		var app = await StartApp();
		while (server.EventHangUps == 0)
			await Task.Delay(10, TestContext.Current.CancellationToken);
		server.HangsUpOnEvents = false;

		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);
	}

	[Fact]
	public async Task WhileTheServerCannotBeReachedTheBotIsShownAsUnknown()
	{
		var server = await StartServer();
		await using var network = new TcpRelay(server.Address.Port);
		await PairAndClose(server.LinkTo(network.Port));
		await server.CreateConnectedBot(Token);
		var app = await StartApp();
		var bot = await app.Shows(() => Bots(app).SingleOrDefault(), b => b is { State: ConnectionState.Connected, IsKnown: true });
		Assert.True(app.Read(() => bot!.Playback.IsKnown));

		network.Cut();

		await app.Shows(() => bot!.IsKnown, known => !known);
		Assert.Equal(AppTexts.BotStateUnknown, app.Read(() => bot!.StateText));
		Assert.False(app.Read(() => bot!.CanConnect || bot.CanDisconnect || bot.Playback.IsKnown));

		network.Restore();

		await app.Shows(() => bot!.IsKnown, known => known);
		Assert.True(app.Read(() => bot!.CanDisconnect && bot.Playback.IsKnown));
	}

	[Fact]
	public async Task ClosingTheAppDoesNotWaitOnItsOwnThread()
	{
		var server = await StartServer();
		await PairAndClose(server.Link);
		await server.CreateConnectedBot(Token);
		var app = await StartApp();
		await app.Shows(() => app.BotList.State, state => state == LinkState.Live);

		// Closes the app as its window does, on the thread of the app; it fails if that waits for the closing.
		await app.DisposeAsync();
	}

	private static IReadOnlyList<BotViewModel> Bots(TestApp app) => [.. app.BotList.Bots];

	private static int StateLoads(RunningServer server, Guid bot) =>
		server.Requests.Count(request => request.StartsWith($"GET /api/v1/bots/{bot}/state ", StringComparison.Ordinal));
}
