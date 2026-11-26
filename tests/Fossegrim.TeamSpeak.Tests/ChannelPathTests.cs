namespace Fossegrim.TeamSpeak.Tests;

public sealed class ChannelPathTests
{
	// Lobby (1) with Music (2) inside, AC/DC (3) beside it, and Music (4) on the top level.
	private static readonly ChannelPath.Channel[] Channels =
	[
		new(1, 0, "Lobby"),
		new(2, 1, "Music"),
		new(3, 0, "AC/DC"),
		new(4, 0, "Music"),
	];

	[Theory]
	[InlineData("Lobby", 1UL)]
	[InlineData("Lobby/Music", 2UL)]
	[InlineData("Music", 4UL)]
	[InlineData(@"AC\/DC", 3UL)]
	[InlineData("/2", 2UL)]
	[InlineData("Lobby/Radio", null)]
	[InlineData("lobby", null)]
	[InlineData("Music/Lobby", null)]
	[InlineData("/9", null)]
	public void FindsTheChannelOfAPath(string path, ulong? expected)
	{
		Assert.Equal(expected, ChannelPath.Find(Channels, path));
	}

	[Fact]
	public void IdOfAChannelIsAPath()
	{
		Assert.Equal(2UL, ChannelPath.Find(Channels, ChannelPath.Of(2)));
	}
}
