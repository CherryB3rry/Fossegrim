using System.Net;
using Fossegrim.Contracts;
using PlayerState = Fossegrim.Contracts.PlayerState;

namespace Fossegrim.Server.Tests;

/// <summary>Pause, resume, skip, stop and volume from the API.</summary>
public sealed class PlayerControlTests : PlayerTest
{
	[Fact]
	public async Task PauseHoldsTheTrackAndResumeGoesOn()
	{
		var (server, bot) = await StartWithBot();
		var audio = server.Voice.Connection.FakeAudio;
		var item = await Playing(server, bot, Zoo);

		using var paused = await bot.Player("pause");

		Assert.Equal(PlayerState.Paused, (await paused.Read<NowPlaying>()).State);
		Assert.True(audio.Paused);
		Assert.NotNull(audio.Current);

		using var resumed = await bot.Player("resume");

		Assert.Equal(PlayerState.Playing, (await resumed.Read<NowPlaying>()).State);
		Assert.False(audio.Paused);
		Assert.Equal(item, (await bot.State()).Player.Current?.Id);
	}
}
