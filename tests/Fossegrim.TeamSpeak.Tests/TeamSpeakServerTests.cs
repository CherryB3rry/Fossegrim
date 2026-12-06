using System.Threading.Channels;
using Fossegrim.Core.Bots;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fossegrim.TeamSpeak.Tests;

/// <summary>
/// Connects to real TeamSpeak servers and is therefore only run by hand. Start the servers first:
/// <code>
/// podman run -d --name fossegrim-ts3 -p 19987:9987/udp -e TS3SERVER_LICENSE=accept docker.io/library/teamspeak:3.13.9
/// podman run -d --name fossegrim-ts6 -p 29987:9987/udp -e TSSERVER_LICENSE_ACCEPTED=accept docker.io/teamspeaksystems/teamspeak6-server:6.0.0-beta14
/// dotnet test --project tests/Fossegrim.TeamSpeak.Tests -- --explicit only
/// </code>
/// <c>FOSSEGRIM_TS3</c> and <c>FOSSEGRIM_TS6</c> replace the addresses of the servers.
/// Tests that kick, ban or change the server need the privilege key the server printed to its log when it was created,
/// once per server: <c>FOSSEGRIM_TS_TOKEN_19987</c> and <c>FOSSEGRIM_TS_TOKEN_29987</c> (with the port of the server).
/// Servers refuse an address that connects more than three or four times within half a minute, for about ten minutes.
/// The tests with the privilege key raise this limit on the server, so run one of them first.
/// </summary>
public sealed class TeamSpeakServerTests
{
	private const string TeamSpeak3 = "127.0.0.1:19987";
	private const string TeamSpeak6 = "127.0.0.1:29987";

	// A server refuses a second connection with the same identity while the first one is still there.
	private readonly Secret identity = new TeamSpeakIdentities().Create();

	// Several runs may meet on a server that keeps running.
	private readonly string nickname = $"Bot {Random.Shared.Next(100_000)}";
	private readonly string channel = $"Music/{Random.Shared.Next(100_000)}";
	private readonly IVoiceConnection connection =
		new TeamSpeakConnectionFactory(NullLoggerFactory.Instance, TimeProvider.System).Create();

	private readonly Channel<ConnectionEvent> changes = Channel.CreateUnbounded<ConnectionEvent>();

	public TeamSpeakServerTests() => connection.ConnectionChanged += change => changes.Writer.TryWrite(change);

	private string ChannelPath => channel.Replace("/", @"\/");

	// One test per server, because the servers refuse clients that connect too often in a short time.
	[Theory(Explicit = true)]
	[InlineData(TeamSpeak3)]
	[InlineData(TeamSpeak6)]
	public async Task JoinsItsChannelAndLeavesAgain(string server)
	{
		await using var observer = await Observer.Connect(Address(server));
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

	[Theory(Explicit = true)]
	[InlineData(TeamSpeak3)]
	[InlineData(TeamSpeak6)]
	public async Task ReportsAChannelItCannotJoinAndGoesBackToTheLastOne(string server)
	{
		await using var observer = await Observer.Connect(Address(server));
		await observer.CreateChannel(channel);

		Assert.Equal("The channel does not exist.", await Connect(server, "Missing " + nickname));
		await observer.Sees(nickname, "Default Channel");
		await Disconnect();

		// TeamSpeak 6 puts the bot as far along the path as it can, from where it goes to the default channel.
		Assert.Equal("The channel does not exist.", await Connect(server, ChannelPath + "/Missing"));
		await observer.Sees(nickname, "Default Channel");
		await Disconnect();

		Assert.Null(await Connect(server, "Missing", lastChannel: await observer.OwnChannel()));
		await observer.Sees(nickname, channel);
		await Disconnect();
	}

	[Theory(Explicit = true)]
	[InlineData(TeamSpeak3)]
	[InlineData(TeamSpeak6)]
	public async Task ReportsAChannelWithAWrongPassword(string server)
	{
		await using var observer = await Observer.Connect(Address(server));
		await observer.CreateChannel(channel, "channel-pw");

		var problem = await Connect(server, ChannelPath, "wrong");

		Assert.Equal("The channel cannot be joined: invalid channel password.", problem);
		await observer.Sees(nickname, "Default Channel");
		await Disconnect();
	}

	[Theory(Explicit = true)]
	[InlineData(TeamSpeak3)]
	[InlineData(TeamSpeak6)]
	public async Task StaysWhereItWasKickedToUntilItIsKickedFromTheServer(string server)
	{
		await using var admin = await Observer.ConnectAsAdmin(Address(server));
		await admin.CreateChannel(channel);
		await Connect(server, ChannelPath);
		await admin.Sees(nickname, channel);

		await admin.KickFromChannel(nickname);

		var moved = Assert.IsType<ConnectionEvent.Moved>(await NextChange());
		await admin.Sees(nickname, "Default Channel");
		Assert.Equal(await admin.ChannelIdOf(nickname), moved.Channel);

		await admin.KickFromServer(nickname, "Go away");

		Assert.Equal(new ConnectionEvent.Lost(ConnectionFailure.KickedFromServer, "Admin kicked the bot from the server: Go away"),
			await NextChange());
		await Disconnect();
	}

	[Theory(Explicit = true)]
	[InlineData(TeamSpeak3)]
	[InlineData(TeamSpeak6)]
	public async Task WrongPasswordAndTooLowSecurityLevelCannotBeFixedByTryingAgain(string server)
	{
		await using var admin = await Observer.ConnectAsAdmin(Address(server));
		try
		{
			await admin.SetServerPassword("server-pw");
			var wrongPassword = await Refused(server, new Secret("wrong"));
			Assert.Equal(ConnectionFailure.WrongServerPassword, wrongPassword.Failure);
			await admin.SetServerPassword(null);

			await admin.SetNeededSecurityLevel(20);
			var tooLow = await Refused(server);
			Assert.Equal(new VoiceConnectionException("The server needs an identity of security level 20.").Message, tooLow.Message);
			Assert.Equal(ConnectionFailure.SecurityLevelTooLow, tooLow.Failure);
		}
		finally
		{
			await admin.SetServerPassword(null);
			await admin.SetNeededSecurityLevel(8);
		}
	}

	[Theory(Explicit = true)]
	[InlineData(TeamSpeak3)]
	[InlineData(TeamSpeak6)]
	public async Task BanCannotBeFixedByTryingAgain(string server)
	{
		await using var admin = await Observer.ConnectAsAdmin(Address(server));
		try
		{
			await Connect(server, null);
			await admin.Sees(nickname, "Default Channel");

			// Bans the address too, which the admin may ignore.
			await admin.Ban(nickname, "Spam");

			Assert.Equal(new ConnectionEvent.Lost(ConnectionFailure.Banned, "Admin banned the bot from the server: Spam"),
				await NextChange());
			await Disconnect();
			var banned = await Refused(server);
			Assert.Equal(ConnectionFailure.Banned, banned.Failure);
			Assert.StartsWith("The bot is banned from the server", banned.Message);
		}
		finally
		{
			await admin.RemoveAllBans();
		}
	}

	[Fact(Explicit = true)]
	public async Task ServerThatIsNotThereCanBeGivenUp()
	{
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		cancellation.CancelAfter(TimeSpan.FromSeconds(2));

		var exception = await Assert.ThrowsAnyAsync<Exception>(() => connection.ConnectAsync(
			new ConnectionSettings("127.0.0.1:19999", nickname, null, identity, null, null), cancellation.Token));

		Assert.True(exception is VoiceConnectionException or OperationCanceledException);
	}

	private async Task<string?> Connect(string server, string? channel, string? channelPassword = null,
		Secret? serverPassword = null, string? lastChannel = null)
	{
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(20));
		return await connection.ConnectAsync(
			new ConnectionSettings(Address(server), nickname, channel, identity, serverPassword,
				channelPassword is null ? null : new Secret(channelPassword), lastChannel),
			timeout.Token);
	}

	private static string Address(string server) =>
		Environment.GetEnvironmentVariable(server == TeamSpeak3 ? "FOSSEGRIM_TS3" : "FOSSEGRIM_TS6") ?? server;

	private Task<VoiceConnectionException> Refused(string server, Secret? serverPassword = null) =>
		Assert.ThrowsAsync<VoiceConnectionException>(() => Connect(server, null, serverPassword: serverPassword));

	private async Task<ConnectionEvent> NextChange() =>
		await changes.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(10));


	private Task Disconnect() => connection.DisconnectAsync(TestContext.Current.CancellationToken);
}
