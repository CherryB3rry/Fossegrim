using Fossegrim.Contracts;
using PlayerState = Fossegrim.Contracts.PlayerState;

namespace Fossegrim.Server.Tests;

/// <summary>
/// The stream of the item that plays next is got while the current one plays, so that a skip or the end of the current
/// one does not wait for yt-dlp.
/// </summary>
public sealed class NextStreamTests : PlayerTest
{
	[Fact]
	public async Task NextItemStartsFromTheStreamThatWasGotBefore()
	{
		var (server, bot) = await StartWithBot();
		var first = await Playing(server, bot);
		var next = await Queued(server, bot, Next, "Never Gonna Give You Up");
		await Eventually.Until(() => Task.FromResult(server.Media.Streamed.Count(track => track.Link == Next) == 1));

		using (await bot.Player("skip", new { currentItemId = first }))
			await server.Voice.Connection.FakeAudio.NextPlayed();

		Assert.Equal(next, (await bot.State()).Player.Current?.Id);
		Assert.Single(server.Media.Streamed, track => track.Link == Next);
	}

	[Fact]
	public async Task NothingIsGotAheadWhileTheCurrentItemIsPaused()
	{
		var (server, bot) = await StartWithBot();
		await Playing(server, bot);
		using (await bot.Player("pause"))
		{
		}

		await Queued(server, bot, Next, "Never Gonna Give You Up");

		Assert.DoesNotContain(server.Media.Streamed, track => track.Link == Next);
	}

	[Fact]
	public async Task StreamOfAnItemThatNoLongerComesNextIsGivenUp()
	{
		var (server, bot) = await StartWithBot();
		await Playing(server, bot);
		var held = server.Media.HoldStream(Next);
		var next = await Queued(server, bot, Next, "Never Gonna Give You Up");
		await held.Asked;

		using (await bot.Remove(next))
			await held.GivenUp;
	}

	[Fact]
	public async Task StreamThatGotTooOldIsGotAgain()
	{
		var (server, bot) = await StartWithBot();
		var first = await Playing(server, bot);
		await Queued(server, bot, Next, "Never Gonna Give You Up");
		await Eventually.Until(() => Task.FromResult(server.Media.Streamed.Count(track => track.Link == Next) == 1));

		Clock.Advance(TimeSpan.FromHours(1));
		server.Voice.Connection.FakeAudio.Progress(TimeSpan.FromSeconds(1));

		await Eventually.Until(() => Task.FromResult(server.Media.Streamed.Count(track => track.Link == Next) == 2));
		using (await bot.Player("skip", new { currentItemId = first }))
			await server.Voice.Connection.FakeAudio.NextPlayed();
		Assert.Equal(2, server.Media.Streamed.Count(track => track.Link == Next));
		await bot.Plays(PlayerState.Starting);
	}
}
