using Fossegrim.Core.Bots;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fossegrim.TeamSpeak.Tests;

/// <summary>
/// Connects to real TeamSpeak servers and is therefore only run by hand. Start the servers first:
/// <code>
/// podman run -d --name fossegrim-ts3 -p 19987:9987/udp -e TS3SERVER_LICENSE=accept docker.io/library/teamspeak:3.13.9
/// podman run -d --name fossegrim-ts6 -p 29987:9987/udp -e TSSERVER_LICENSE_ACCEPTED=accept docker.io/teamspeaksystems/teamspeak6-server:6.0.0-beta14
/// dotnet test tests/Fossegrim.TeamSpeak.Tests -- xUnit.Explicit=only
/// </code>
/// </summary>
public sealed class TeamSpeakServerTests
{
	private const string TeamSpeak3 = "127.0.0.1:19987";
	private const string TeamSpeak6 = "127.0.0.1:29987";

	private static readonly Secret Identity = new TeamSpeakIdentities().Create();

	// Several runs may meet on a server that keeps running.
	private readonly string nickname = $"Bot {Random.Shared.Next(100_000)}";
	private readonly string channel = $"Music/{Random.Shared.Next(100_000)}";
	private readonly IVoiceConnection connection =
		new TeamSpeakConnectionFactory(NullLoggerFactory.Instance, TimeProvider.System).Create();

	private string ChannelPath => channel.Replace("/", @"\/");

	// One test per server, because the servers refuse clients that connect too often in a short time.
	[Theory(Explicit = true)]
	[InlineData(TeamSpeak3)]
	[InlineData(TeamSpeak6)]
	public async Task JoinsItsChannelAndLeavesAgain(string server)
	{
		await using var observer = await Observer.Connect(server);
		await observer.CreateChannel(channel);

		await Connect(server, ChannelPath);
		await observer.Sees(nickname, channel);

		await Disconnect();
		await observer.Sees(nickname, null);

		var protectedChannel = channel + " (protected)";
		await observer.CreateChannel(protectedChannel, "channel-pw");
		await Connect(server, ChannelPath + " (protected)", "channel-pw");
		await observer.Sees(nickname, protectedChannel);
		await Disconnect();
	}

	[Fact(Explicit = true)]
	public async Task ServerThatIsNotThereCanBeGivenUp()
	{
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		cancellation.CancelAfter(TimeSpan.FromSeconds(2));

		var exception = await Assert.ThrowsAnyAsync<Exception>(() => connection.ConnectAsync(
			new ConnectionSettings("127.0.0.1:19999", nickname, null, Identity, null, null), cancellation.Token));

		Assert.True(exception is VoiceConnectionException or OperationCanceledException);
	}

	private async Task Connect(string server, string? channel, string? channelPassword = null)
	{
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(20));
		await connection.ConnectAsync(
			new ConnectionSettings(server, nickname, channel, Identity, null,
				channelPassword is null ? null : new Secret(channelPassword)),
			timeout.Token);
	}

	private Task Disconnect() => connection.DisconnectAsync(TestContext.Current.CancellationToken);
}
