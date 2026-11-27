using PlayerState = Fossegrim.Contracts.PlayerState;

namespace Fossegrim.Server.Tests;

/// <summary>
/// Skip, stop and shutdown leave nothing running: the audio source, which holds ffmpeg, is disposed, and getting a stream,
/// which runs yt-dlp, is given up.
/// </summary>
public sealed class NoProcessLeftTests : PlayerTest
{
	[Fact]
	public async Task SkipGivesUpTheStreamOfATrackThatIsStarting()
	{
		var (server, bot) = await StartWithBot();
		var first = await Playing(server, bot);
		var held = server.Media.HoldStream(Next);
		await Queued(server, bot, Next, "Never Gonna Give You Up");
		using (await bot.Player("skip", new { currentItemId = first }))
			await held.Asked;
		var starting = await bot.Plays(PlayerState.Starting);

		using var response = await bot.Player("skip", new { currentItemId = starting.Player.Current!.Id });

		await held.GivenUp;
	}

	[Fact]
	public async Task StopGivesUpTheStreamOfATrackThatIsStartingAndDisposesWhatPlays()
	{
		var (server, bot) = await StartWithBot();
		server.Media.Add(Zoo, "Me at the zoo");
		var held = server.Media.HoldStream(Zoo);
		await ConnectSuccessfully(server, bot);
		using (await bot.Enqueue(Zoo))
			await held.Asked;

		using var response = await bot.Player("stop");

		await held.GivenUp;
		await bot.Plays(PlayerState.Idle);
	}

	[Fact]
	public async Task ShutdownGivesUpTheStreamOfATrackThatIsStarting()
	{
		var (server, bot) = await StartWithBot();
		server.Media.Add(Zoo, "Me at the zoo");
		var held = server.Media.HoldStream(Zoo);
		await ConnectSuccessfully(server, bot);
		using (await bot.Enqueue(Zoo))
			await held.Asked;

		await server.DisposeAsync();

		await held.GivenUp;
	}

	[Fact]
	public async Task ShutdownDisposesWhatPlays()
	{
		var (server, bot) = await StartWithBot();
		await Playing(server, bot);
		var source = await server.Media.NextOpened();

		await server.DisposeAsync();

		Assert.True(source.IsDisposed);
	}
}
