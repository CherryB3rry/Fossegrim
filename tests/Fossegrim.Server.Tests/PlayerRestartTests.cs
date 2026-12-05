using Fossegrim.Contracts;
using PlayerState = Fossegrim.Contracts.PlayerState;

namespace Fossegrim.Server.Tests;

/// <summary>After a restart of the server, the player goes on as it was: at the same volume, and where the track was.</summary>
public sealed class PlayerRestartTests : PlayerTest
{
	[Fact]
	public async Task TrackGoesOnWhereItWasOnceTheBotIsConnectedAgain()
	{
		var (first, bot) = await StartWithBot();
		var item = await Playing(first, bot);
		first.Voice.Connection.FakeAudio.Progress(TimeSpan.FromSeconds(12));
		await bot.Has(state => state.Player.Position == TimeSpan.FromSeconds(12), "at 12 seconds");
		await first.DisposeAsync();

		var second = StartServer();
		(await second.Voice.Connection.NextAttempt()).Succeed();

		var opened = await second.Media.NextOpened();
		Assert.Equal(TimeSpan.FromSeconds(12), opened.Start);
		var audio = second.Voice.Connection.FakeAudio;
		Assert.Same(opened, await audio.NextPlayed());
		audio.Start();
		var playing = await bot.On(second).Plays(PlayerState.Playing);
		Assert.Equal(item, playing.Player.Current?.Id);
		Assert.Equal("Me at the zoo", await second.Voice.Connection.NextDescription());
		// It goes on; it does not start again.
		Assert.Empty(second.Voice.Connection.SentChats);
		Assert.Single(await bot.On(second).History());
	}

	[Fact]
	public async Task TrackThatWasPausedStaysPausedUntilItIsResumed()
	{
		var (first, bot) = await StartWithBot();
		var item = await Playing(first, bot);
		first.Voice.Connection.FakeAudio.Progress(TimeSpan.FromSeconds(5));
		await bot.Has(state => state.Player.Position == TimeSpan.FromSeconds(5), "at 5 seconds");
		using (await bot.Player("pause"))
		{
		}
		await first.DisposeAsync();

		var second = StartServer();
		var after = bot.On(second);
		(await second.Voice.Connection.NextAttempt()).Succeed();
		await after.Reaches(ConnectionState.Connected);

		var state = await after.State();
		Assert.Equal((PlayerState.Paused, item, TimeSpan.FromSeconds(5)), (state.Player.State, state.Player.Current?.Id, state.Player.Position));
		Assert.Equal(0, second.Media.OpenedCount);
		using (await after.Player("resume"))
			Assert.Equal(TimeSpan.FromSeconds(5), (await second.Media.NextOpened()).Start);
	}

	[Fact]
	public async Task TrackWaitsWhereItWasWhileTheBotIsNotConnected()
	{
		var (first, bot) = await StartWithBot();
		using (var changed = await bot.Put("settings", new { serverAddress = "ts.example.net:9988", nickname = "Music", connectOnStart = false }))
			changed.EnsureSuccessStatusCode();
		var item = await Playing(first, bot);
		first.Voice.Connection.FakeAudio.Progress(TimeSpan.FromSeconds(9));
		await bot.Has(state => state.Player.Position == TimeSpan.FromSeconds(9), "at 9 seconds");
		await first.DisposeAsync();

		var second = StartServer();
		var after = bot.On(second);

		var state = await after.State();
		Assert.Equal((ConnectionState.Stopped, PlayerState.Paused, item, TimeSpan.FromSeconds(9)),
			(state.Connection.State, state.Player.State, state.Player.Current?.Id, state.Player.Position));
		await ConnectSuccessfully(second, after);
		Assert.Equal(TimeSpan.FromSeconds(9), (await second.Media.NextOpened()).Start);
	}

	[Fact]
	public async Task VolumeStays()
	{
		var (first, bot) = await StartWithBot();
		using (var set = await bot.Volume(30))
			set.EnsureSuccessStatusCode();
		await first.DisposeAsync();

		var second = StartServer();

		Assert.Equal(30, (await bot.On(second).State()).Player.Volume);
		Assert.Equal(30, second.Voice.Connection.FakeAudio.Volume);
	}

	[Fact]
	public async Task StoppedPlayerHasNothingToGoOnWith()
	{
		var (first, bot) = await StartWithBot();
		await Playing(first, bot);
		using (await bot.Player("stop"))
		{
		}
		await first.DisposeAsync();

		var second = StartServer();

		var state = await bot.On(second).State();
		Assert.Equal((PlayerState.Idle, null), (state.Player.State, state.Player.Current));
	}
}
